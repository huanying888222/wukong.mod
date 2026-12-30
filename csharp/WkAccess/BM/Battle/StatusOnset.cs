using System;
using System.Collections.Generic;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.UI;
using b1;
using BtlShare;
using UnrealEngine.Engine;

namespace WkAccess.BM.Battle;

/// <summary>
/// 第 43、45 项：只由游戏事件驱动的四灾与特殊状态首次生效提示。
/// 没有计时器、线程、帧任务或主动扫描；只在事件到达时核对当前控制角色及通知所指的生效实例。
/// </summary>
internal static class StatusOnset
{
    static readonly EAbnormalStateType[] Abnormals =
    {
        EAbnormalStateType.Abnormal_Poison, EAbnormalStateType.Abnormal_Burn,
        EAbnormalStateType.Abnormal_Freeze, EAbnormalStateType.Abnormal_Thunder
    };

    internal enum SpecialKind { Voice, Gold, Lava }

    internal interface IListener
    {
        void Abnormal(EAbnormalStateType type, bool present, bool baseline);
        void Added(int id, SpecialKind kind, bool baseline);
        void Removed(int id);
        void Cleared();
    }

    static bool _started;
    static Root? _root;

    /// <summary>模组本轮入口调用。world 可为空；稍后由既有场景生命周期再对账。</summary>
    internal static void Start(Func<IListener> create, UObject? world = null)
    {
        try
        {
            _started = true;
            if (_root == null) _root = new Root(create);
            if (SceneMonitor.WorldReady) _root.TryInit(world ?? WkUtils.GetWorld());
        }
        catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 启动异常: {ex.GetType().Name}"); }
    }

    /// <summary>只做事件订阅对账；世界晚到或某次部分订阅失败后，由已有生命周期事件再次调用。</summary>
    internal static bool TryInit(UObject? world = null)
    {
        try
        {
            if (!_started || !SceneMonitor.WorldReady) return false;
            var root = _root;
            if (root == null) return false;
            return root.TryInit(world ?? WkUtils.GetWorld());
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[StatusOnset] 初始化异常: {ex.GetType().Name}");
            return false;
        }
    }

    /// <summary>模组卸载/热重载入口调用：先作废旧轮，再逐项退订；重复调用无副作用。</summary>
    internal static void Stop()
    {
        _started = false;
        var root = _root;
        _root = null;
        if (root == null) return;
        try { root.Dispose(); }
        catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 停止异常: {ex.GetType().Name}"); }
    }

    static bool IsCandidate(BuffInstData? inst)
    {
        if (inst == null || inst.BuffID <= 0 || !inst.bActive || inst.Layer <= 0) return false;
        if (inst.Duration > 0f && inst.LeftTime <= 0f) return false;
        return inst.BuffSourceType is not (EBuffSourceType.AbnormalState or EBuffSourceType.Armor or
            EBuffSourceType.EquipFabao or EBuffSourceType.PlayerItem or EBuffSourceType.Talent);
    }

    static bool Named(string tip, string name) =>
        tip == name || tip.StartsWith(name + "，", StringComparison.Ordinal) ||
        tip.StartsWith(name + "：", StringComparison.Ordinal) ||
        tip.StartsWith(name + "。", StringComparison.Ordinal) ||
        tip.StartsWith(name + ":", StringComparison.Ordinal);

    /// <summary>
    /// 45：从通知的 BuffID 对应的游戏行读取文案与效果。这里不按地图、章节、地表或血量猜；
    /// 数字 ID 名单未在可用原件中得到证实，因此不写死任何真实 ID，只认游戏行里可验证的状态身份。
    /// </summary>
    internal static SpecialKind? IdentifySpecial(int buffId)
    {
        if (buffId <= 0) return null;
        var row = GameDBRuntime.GetFUStBuffDesc(buffId);
        if (row == null) return null;
        var tip = B1WidgetResolvers.CleanRichText(DescText.Read(row, nameof(FUStBuffDesc.BuffTips)))?.Trim() ?? "";
        if (tip.Length == 0) return null;
        if (tip.Contains("免疫") || tip.Contains("抵御") || tip.Contains("免受") || tip.Contains("解除"))
            return null;
        if (row.BuffCategory == EBuffAndSkillEffectCategory.Positive) return null;

        bool life = false, stamina = false, attack = false, restrict = false;
        foreach (var effect in row.BuffEffects)
        {
            if (effect == null) continue;
            var args = effect.EffectParams;
            if (effect.EffectType == EBuffAndSkillEffectType.SetSimpleState)
                restrict |= args.Contains((int)EBGUSimpleState.IgnoreUnitTransSkill);
            if (effect.EffectType != EBuffAndSkillEffectType.AddAttr || args.Count == 0) continue;
            var stat = (EBGUAttrFloat)args[0];
            float amount = effect.EffectParamsFloat.Count > 0 ? effect.EffectParamsFloat[0] : args.Count > 1 ? args[1] : 0;
            if (stat == EBGUAttrFloat.HpMaxMul && amount < 0) life = true;
            if (stat == EBGUAttrFloat.StaminaMaxMul && amount < 0) stamina = true;
            if (stat == EBGUAttrFloat.AtkMul && amount > 0) attack = true;
        }

        if (Named(tip, "魔音") || Named(tip, "魔音贯耳") || Named(tip, "魔音入耳"))
            return SpecialKind.Voice;
        if (Named(tip, "金光阵")) return SpecialKind.Gold;
        if (Named(tip, "熔岩灼伤") || Named(tip, "受熔岩灼伤影响"))
            return SpecialKind.Lava;

        // 文案不是标准开头时，须同时有“关键词 + 对应效果组”，不把普通减益凭相似词归进来。
        if (tip.Contains("魔音") && life && (attack || restrict))
            return SpecialKind.Voice;
        if (tip.Contains("金光阵") && stamina &&
            (restrict || row.BuffCategory == EBuffAndSkillEffectCategory.Negative))
            return SpecialKind.Gold;
        return null;
    }

    sealed class Root : IDisposable
    {
        internal readonly Func<IListener> Create;
        internal Root(Func<IListener> create) => Create = create;
        bool _leaving;
        internal BGW_EventCollection? Scene;
        internal BPS_GSEventCollection? Player;
        internal Binding? Bound;
        UObject? _world;
        bool _sceneSubscribed;
        bool _playerSubscribed;
        bool _disposed;

        internal bool IsCurrent => !_disposed && ReferenceEquals(StatusOnset._root, this) && StatusOnset._started;

        internal bool TryInit(UObject? world)
        {
            if (!IsCurrent || world == null) return false;
            // 新的场景事件集使用独立接收对象，退订前已经复制出去的委托也不能干扰新场景。
            if (Scene != null && BGW_EventCollection.Get(world) is { } scene && !ReferenceEquals(Scene, scene))
            {
                var next = new Root(Create);
                _root = next;
                Dispose();
                return next.TryInit(world);
            }
            if (!ReferenceEquals(_world, world))
            {
                DetachBinding();
                _world = world;
            }
            bool any = false;
            try { any |= EnsureScene(world); }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 场景订阅异常: {ex.GetType().Name}"); }
            try { any |= EnsurePlayer(world); }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 换角订阅异常: {ex.GetType().Name}"); }
            try { if (!_leaving) any |= BindCurrent(); }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 角色订阅异常: {ex.GetType().Name}"); }
            return any;
        }

        internal static void Quiet(string action, Action run)
        {
            try { run(); }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] {action}失败: {ex.GetType().Name}"); }
        }

        bool EnsureScene(UObject world)
        {
            var events = BGW_EventCollection.Get(world);
            if (events == null) return _sceneSubscribed;
            if (ReferenceEquals(events, Scene) && _sceneSubscribed) return true;
            if (Scene != null) DetachScene();
            Scene = events;
            try
            {
                events.Evt_PreLoadMap += OnLeaving;
                events.Evt_OnSeamlessTravelStart += OnTravelStart;
                events.Evt_leavingMap += OnLeavingVoid;
                events.Evt_NextChapterTravelBegin += OnChapterTravel;
                events.Evt_ClearAllGameData += OnClearAll;
                events.Evt_PlayerControllerEndPlay += OnControllerEnd;
                events.Evt_PostLoadMapWithWorld += OnWorldReady;
                events.Evt_PostSeamlessTravel += OnWorldReady;
                events.Evt_OpenLevelFinished += OnWorldReady;
                events.Evt_OnTeleportFinished += OnTeleportReady;
                events.Evt_OnPlayerPostLogin += OnWorldReady;
                events.Evt_PlayerDelayBeginPlayFinished += OnWorldReady;
                _sceneSubscribed = true;
                A11yLog.Info("[StatusOnset] 已订场景/换角生命周期事件（仅订阅，不新增定时器）");
                return true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[StatusOnset] 场景生命周期订阅失败，已撤回: {ex.GetType().Name}");
                DetachScene();
                return false;
            }
        }

        bool EnsurePlayer(UObject world)
        {
            var events = BPS_EventCollectionCS.GetLocal(world);
            if (events == null)
            {
                if (Player != null) DetachPlayer();
                return false;
            }
            if (ReferenceEquals(events, Player) && _playerSubscribed) return true;
            if (Player != null) DetachPlayer();
            Player = events;
            try
            {
                events.Evt_OnControlledPawnChange_Local += OnPawnChanging;
                events.Evt_BPS_OnControlledPawnChange += OnPawnChanged;
                _playerSubscribed = true;
                return true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[StatusOnset] 换角色订阅失败，已撤回: {ex.GetType().Name}");
                DetachPlayer();
                return false;
            }
        }

        bool BindCurrent()
        {
            var actor = WkUtils.GetControlledPawn();
            if (actor == null || actor.IsDestroyed)
            {
                DetachBinding();
                return false;
            }
            if (Bound != null && Bound.Matches(actor)) return true;
            DetachBinding();
            return Bind(actor);
        }

        bool Bind(AActor actor)
        {
            if (!IsCurrent || actor == null || actor.IsDestroyed) return false;
            var events = BUS_EventCollectionCS.Get(actor);
            if (events == null) return false;
            Binding? binding = null;
            try
            {
                binding = new Binding(this, actor, events);
                Bound = binding;
                if (binding.Subscribe()) return true;
                if (ReferenceEquals(Bound, binding)) Bound = null;
                binding.Dispose();
                return false;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[StatusOnset] 绑定失败，已撤回: {ex.GetType().Name}");
                if (binding != null && ReferenceEquals(Bound, binding)) Bound = null;
                binding?.Dispose();
                return false;
            }
        }

        bool SceneValid => IsCurrent && _sceneSubscribed;
        bool PlayerValid => IsCurrent && _playerSubscribed;

        void Leave()
        {
            if (!SceneValid) return;
            _leaving = true;
            DetachBinding();
        }

        void OnLeaving(string _) => Leave();
        void OnTravelStart(string _) => Leave();
        void OnLeavingVoid() => Leave();
        void OnChapterTravel(int _) => Leave();
        void OnClearAll() => Leave();
        void OnControllerEnd() => Leave();

        void OnWorldReady()
        {
            if (!SceneValid) return;
            _leaving = false;
            StatusOnset.TryInit();
        }

        void OnTeleportReady()
        {
            if (!SceneValid) return;
            DetachBinding();
            OnWorldReady();
        }

        // 事件参数可能先于控制权交接或已经过时。以通知当下的控制角色为准。
        void OnPawnChanging(AActor oldPawn, AActor newPawn)
        {
            if (PlayerValid && !_leaving) StatusOnset.TryInit();
        }

        void OnPawnChanged(APawn pawn)
        {
            if (PlayerValid && !_leaving) StatusOnset.TryInit();
        }

        internal void DetachBinding()
        {
            var binding = Bound;
            Bound = null;
            if (binding == null) return;
            try { binding.Dispose(); }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 角色退订异常: {ex.GetType().Name}"); }
        }

        void DetachScene()
        {
            var events = Scene;
            Scene = null;
            _sceneSubscribed = false;
            if (events == null) return;
            Quiet("场景事件退订", () => events.Evt_PreLoadMap -= OnLeaving);
            Quiet("场景事件退订", () => events.Evt_OnSeamlessTravelStart -= OnTravelStart);
            Quiet("场景事件退订", () => events.Evt_leavingMap -= OnLeavingVoid);
            Quiet("场景事件退订", () => events.Evt_NextChapterTravelBegin -= OnChapterTravel);
            Quiet("场景事件退订", () => events.Evt_ClearAllGameData -= OnClearAll);
            Quiet("场景事件退订", () => events.Evt_PlayerControllerEndPlay -= OnControllerEnd);
            Quiet("场景事件退订", () => events.Evt_PostLoadMapWithWorld -= OnWorldReady);
            Quiet("场景事件退订", () => events.Evt_PostSeamlessTravel -= OnWorldReady);
            Quiet("场景事件退订", () => events.Evt_OpenLevelFinished -= OnWorldReady);
            Quiet("场景事件退订", () => events.Evt_OnTeleportFinished -= OnTeleportReady);
            Quiet("场景事件退订", () => events.Evt_OnPlayerPostLogin -= OnWorldReady);
            Quiet("场景事件退订", () => events.Evt_PlayerDelayBeginPlayFinished -= OnWorldReady);
        }

        void DetachPlayer()
        {
            var events = Player;
            Player = null;
            _playerSubscribed = false;
            if (events == null) return;
            Quiet("换角色事件退订", () => events.Evt_OnControlledPawnChange_Local -= OnPawnChanging);
            Quiet("换角色事件退订", () => events.Evt_BPS_OnControlledPawnChange -= OnPawnChanged);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _sceneSubscribed = false;
            _playerSubscribed = false;
            DetachBinding();
            DetachScene();
            DetachPlayer();
            _world = null;
        }
    }

    sealed class Binding : IDisposable
    {
        readonly Root _owner;
        internal readonly AActor Actor;
        readonly BUS_GSEventCollection _events;
        readonly IListener _listener;
        readonly Dictionary<int, BuffInstData> _pending = new();
        BindDictInt_BuffInstData? _dictionary;
        bool _disposed;
        bool _subscribed;
        bool _watchEffect;
        Action? _clear;

        internal bool Matches(AActor actor) => !_disposed && ReferenceEquals(Actor, actor) &&
            ReferenceEquals(_events, BUS_EventCollectionCS.Get(actor)) &&
            ReferenceEquals(_dictionary, BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(actor)?.BuffInstsDict);

        internal Binding(Root owner, AActor actor, BUS_GSEventCollection events)
        {
            _owner = owner;
            Actor = actor;
            _events = events;
            _listener = owner.Create();
        }

        bool Current => SceneMonitor.WorldReady && !_disposed && _subscribed && _owner.IsCurrent && ReferenceEquals(_owner.Bound, this) &&
            !Actor.IsDestroyed && ReferenceEquals(WkUtils.GetControlledPawn(), Actor) &&
            ReferenceEquals(_events, BUS_EventCollectionCS.Get(Actor));

        void SeedAbnormalBaseline()
        {
            foreach (var entry in Abnormals)
            {
                try
                {
                    // 只读当前角色的四个最终状态，不枚举世界、不等待、不补报已有状态。
                    if (BGUFuncLib_AbnormalState.IsInFinalAbnormalState(Actor, entry))
                        _listener.Abnormal(entry, true, true);
                }
                catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 异常状态基线失败: {ex.GetType().Name}"); }
            }
        }

        void SeedSpecialBaseline()
        {
            try
            {
                var buffs = BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(Actor);
                if (buffs == null) return;
                var all = buffs.GetAllBuffInstData();
                if (all == null) return;
                foreach (var inst in all)
                {
                    try
                    {
                        if (inst != null) Observe(inst, true);
                    }
                    catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 特殊状态基线失败: {ex.GetType().Name}"); }
                }
            }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 特殊状态基线读取失败: {ex.GetType().Name}"); }
        }

        internal bool Subscribe()
        {
            try
            {
                _events.Evt_OnTrigerAbnormalFinalEffect += OnAbnormalTriggered;
                _events.Evt_AbnormalRemoved += OnAbnormalRemoved;
                _events.Evt_BuffInstsDictOnAdd += OnBuffAdded;
                _events.Evt_BuffInstsDictOnRemove += OnBuffRemoved;
                TrackDictionary(BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(Actor)?.BuffInstsDict);
                SeedAbnormalBaseline();
                SeedSpecialBaseline();
                _subscribed = true;
                A11yLog.Info($"[StatusOnset] 已订当前角色异常/效果通知: {Actor.GetType().Name}");
                return true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[StatusOnset] 角色通知仅部分订阅成功，正在全部撤回: {ex.GetType().Name}");
                Dispose();
                return false;
            }
        }

        void OnAbnormalTriggered(EAbnormalStateType type, int buffId)
        {
            try
            {
                if (!Current) return;
                if (Array.IndexOf(Abnormals, type) < 0) return;
                if (!BGUFuncLib_AbnormalState.IsInFinalAbnormalState(Actor, type)) return;
                _listener.Abnormal(type, true, false);
            }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 异常生效处理失败: {ex.GetType().Name}"); }
        }

        void OnAbnormalRemoved(EAbnormalStateType type)
        {
            try
            {
                if (!Current) return;
                if (Array.IndexOf(Abnormals, type) < 0) return;
                // 解除事件若迟到，而游戏手上已在最终状态，不能把新一轮生效的账删掉。
                if (BGUFuncLib_AbnormalState.IsInFinalAbnormalState(Actor, type)) return;
                _listener.Abnormal(type, false, false);
            }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 异常解除处理失败: {ex.GetType().Name}"); }
        }

        void TrackDictionary(BindDictInt_BuffInstData? next)
        {
            if (ReferenceEquals(_dictionary, next)) return;
            UntrackDictionary();
            ClearSpecial();
            if (next == null) return;
            _dictionary = next;
            _clear = () =>
            {
                if (_subscribed && _owner.IsCurrent && ReferenceEquals(_owner.Bound, this) &&
                    ReferenceEquals(_dictionary, next)) ClearSpecial();
            };
            try { next.OnClear += _clear; }
            catch { UntrackDictionary(); throw; }
        }

        void UntrackDictionary()
        {
            var old = _dictionary;
            var clear = _clear;
            _dictionary = null;
            _clear = null;
            if (old != null && clear != null) Root.Quiet("效果清空退订", () => old.OnClear -= clear);
        }

        void Observe(BuffInstData inst, bool baseline)
        {
            if (!IsCandidate(inst)) return;
            int id = inst.BuffID;
            var kind = IdentifySpecial(id);
            if (!kind.HasValue) return;
            if (inst.DelayTime > 0f)
            {
                // 只有明确识别出的延迟项存在时才订阅。不到点、不猜倒计时。
                _pending[id] = inst;
                if (!_watchEffect)
                {
                    try
                    {
                        _events.Evt_TriggerSkillEffectByBuff += OnEffect;
                        _watchEffect = true;
                    }
                    catch
                    {
                        _pending.Clear();
                        Root.Quiet("延迟效果撤回", () => _events.Evt_TriggerSkillEffectByBuff -= OnEffect);
                        throw;
                    }
                }
                return;
            }
            ForgetPending(id);
            _listener.Added(id, kind.Value, baseline);
        }

        void ForgetPending(int id)
        {
            _pending.Remove(id);
            StopWatchingIfIdle();
        }

        void StopWatchingIfIdle()
        {
            if (!_watchEffect || _pending.Count != 0) return;
            _watchEffect = false;
            Root.Quiet("延迟效果退订", () => _events.Evt_TriggerSkillEffectByBuff -= OnEffect);
        }

        void OnEffect(int id, AActor target, int index, in FEffectInstReq request, bool periodical)
        {
            try
            {
                if (!_pending.TryGetValue(id, out var expected) || periodical ||
                    !ReferenceEquals(Actor, target) || !Current) return;
                var row = GameDBRuntime.GetFUStBuffDesc(id);
                if (row == null || index < 0 || index >= row.BuffEffects.Count) return;
                var trigger = row.BuffEffects[index].EffectTrigger;
                if (trigger is not (EBuffEffectTriggerType.Generation or EBuffEffectTriggerType.Time or
                    EBuffEffectTriggerType.LayerMax)) return;
                var buffs = BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(Actor);
                if (buffs == null || !buffs.GetBuffInstData(id, out var current) ||
                    !ReferenceEquals(expected, current) || current.BuffID != id || current.DelayTime > 0f) return;
                Observe(current, false);
            }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 延迟效果处理失败: {ex.GetType().Name}"); }
        }

        void OnBuffAdded(int buffId, float duration, EBuffSourceType source, AActor caster)
        {
            try
            {
                if (!Current) return;
                var buffs = BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(Actor);
                if (buffs == null || !buffs.GetBuffInstData(buffId, out var inst) || inst == null ||
                    inst.BuffID != buffId) return;
                TrackDictionary(buffs.BuffInstsDict);
                Observe(inst, false);
            }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 效果生效处理失败: {ex.GetType().Name}"); }
        }

        void OnBuffRemoved(int buffId)
        {
            try
            {
                if (!Current) return;
                // 原生通知在删键之后发出。同编号已经重建时忽略迟到的移除。
                var buffs = BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(Actor);
                if (buffs == null || buffs.GetBuffInstData(buffId, out _)) return;
                ForgetPending(buffId);
                _listener.Removed(buffId);
            }
            catch (Exception ex) { A11yLog.Warning($"[StatusOnset] 效果解除处理失败: {ex.GetType().Name}"); }
        }

        void ClearSpecial()
        {
            _pending.Clear();
            StopWatchingIfIdle();
            _listener.Cleared();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _subscribed = false;
            _pending.Clear();
            StopWatchingIfIdle();
            UntrackDictionary();
            Root.Quiet("异常生效退订", () => _events.Evt_OnTrigerAbnormalFinalEffect -= OnAbnormalTriggered);
            Root.Quiet("异常解除退订", () => _events.Evt_AbnormalRemoved -= OnAbnormalRemoved);
            Root.Quiet("效果添加退订", () => _events.Evt_BuffInstsDictOnAdd -= OnBuffAdded);
            Root.Quiet("效果解除退订", () => _events.Evt_BuffInstsDictOnRemove -= OnBuffRemoved);
        }
    }
}
