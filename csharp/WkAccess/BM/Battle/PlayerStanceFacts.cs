using ArchiveB1;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM;
using DelVoid = b1.EventDelDefine.Del_Void;
using DelPawn = b1.EventDelDefine.Del_Param_APawn;

namespace WkAccess.BM.Battle;

/// <summary>
/// 第 42 项：只报告当前操控角色已提交的棍式切换成功。
///
/// <para>唯一来源是玩家自己 <c>BUS_GSEventCollection.Evt_OnWeaponStanceSwitchSuccess</c>
/// （反编译：<c>b1.BUIASwitchWeaponPoseBase.OnTriggerInputAction</c> 只发
/// <c>Evt_SwitchWeaponPoseByType</c> 请求；这个 Success 是后续真切换成功才发的通知）。
/// 不轮询 HUD/绑定属性，不从请求推断结果，不调用任何游戏动作或写棍式。</para>
///
/// <para>每次订阅都核对：存活本轮、该闭包的代次、仍是当前操控 pawn、仍在游戏内、
/// 读到的仍是原订阅对象。订阅时先读一次当前棍式只作为基线；首次事件若没有基线也只补基线。
/// 重复、未知值、失败（没有 Success）、旧 pawn / 旧轮的迟到回调均不出声。</para>
///
/// <para>BM 只发布“事实已变”的通知 <see cref="Changed"/>，是否朗读、读什么、
/// 用哪个出口由 A11yMod 的 <see cref="global::WkAccess.A11yMod.Features.Control.StanceSwitchSpeech"/> 决定。</para>
/// </summary>
internal static class PlayerStanceFacts
{
    /// <summary>真实新棍式（Heavy/Prop/Poke 且与上一基线不同）只发一次。</summary>
    internal static event Action<Stance>? Changed;

    static bool _started;
    static AActor? _pawn;
    static BUS_GSEventCollection? _events;
    static DelVoid? _onSuccess;
    static BPS_GSEventCollection? _pawnEvents;
    static DelPawn? _onControlledPawnChanged;
    static int _pawnGeneration;
    static Stance? _baseline;
    static int _generation;
    static bool _warned;

    internal static bool Started => _started;
    internal static bool Subscribed => _events != null && _onSuccess != null;
    internal static AActor? SubscribedPawn => _pawn;

    /// <summary>ModMain.Init 调用（公共初始化接线只在完整镜像）。重复调用不清基线、不叠加订阅。</summary>
    internal static void Start()
    {
        if (_started) return;
        _started = true;
        _warned = false;
        try
        {
            SubscribePawnChange();
            BindCurrentPawn();
            A11yLog.Info("[棍式] 事实观察已启动：只读成功事件与当前棍式，初始值只建基线");
        }
        catch (Exception ex) { WarnOnce("startup", ex); }
    }

    /// <summary>场景 / 角色可能已换：只做一次现读和必要重订，不建计时器。</summary>
    internal static void OnSceneReady()
    {
        if (!_started) return;
        try
        {
            SubscribePawnChange();
            BindCurrentPawn();
        }
        catch (Exception ex) { WarnOnce("ready", ex); }
    }

    /// <summary>换图前作废当前对象与代次；旧事件集残余的 Success 回调不能借新轮复活。</summary>
    internal static void Reset(string reason)
    {
        try
        {
            UnbindPlayer();
            UnsubscribePawnChange();
            A11yLog.Debug($"[棍式] 事实观察清账（{reason}）");
        }
        catch (Exception ex) { WarnOnce("reset", ex); }
    }

    /// <summary>ModMain.DeInit 调用：退订、作废代次并清基线。可重复调用。</summary>
    internal static void Stop()
    {
        _started = false;
        try
        {
            UnbindPlayer();
            UnsubscribePawnChange();
            A11yLog.Info("[棍式] 事实观察已停止：退订成功事件，旧轮不再发布");
        }
        catch (Exception ex) { WarnOnce("stop", ex); }
    }

    static void BindCurrentPawn()
    {
        var pawn = WkUtils.GetControlledPawn();
        if (pawn == null || pawn.IsDestroyed)
        {
            // 当前玩家尚未就绪 / 已离开：不保留可被旧回调利用的订阅。
            if (_pawn != null) UnbindPlayer();
            return;
        }
        if (ReferenceEquals(pawn, _pawn))
        {
            // 同一个 pawn 但事件集换对象时重订（含同引用重建）；仍然先建基线。
            BUS_GSEventCollection? col;
            try { col = BUS_EventCollectionCS.Get(pawn); }
            catch { col = null; }
            if (col != null && ReferenceEquals(col, _events)) return;
        }
        Bind(pawn);
    }

    /// <summary>只订这一个当前 pawn 的玩家事件集。订阅失败回滚，等待下一次场景就绪重试。</summary>
    static void Bind(AActor pawn)
    {
        UnbindPlayer();
        if (!_started || pawn.IsDestroyed || !ReferenceEquals(pawn, WkUtils.GetControlledPawn())) return;

        BUS_GSEventCollection? col = null;
        int token = unchecked(++_generation);
        try
        {
            col = BUS_EventCollectionCS.Get(pawn);
            if (col == null) return;
            _pawn = pawn;
            _events = col;
            _onSuccess = () => OnSuccess(token);
            col.Evt_OnWeaponStanceSwitchSuccess += _onSuccess;

            _baseline = ReadStance();
            A11yLog.Info($"[棍式] 已订阅当前玩家成功事件；基线={(_baseline.HasValue ? StanceName(_baseline.Value) : "暂不可读")}");
        }
        catch (Exception ex)
        {
            try { if (col != null && _onSuccess != null) col.Evt_OnWeaponStanceSwitchSuccess -= _onSuccess; } catch { }
            _pawn = null; _events = null; _onSuccess = null; _baseline = null;
            WarnOnce("bind", ex);
        }
    }

    static void UnbindPlayer()
    {
        unchecked { ++_generation; }   // 先作废旧闭包，再摘订阅
        var col = _events;
        var handler = _onSuccess;
        _events = null; _onSuccess = null; _pawn = null;
        _baseline = null;
        if (col != null && handler != null)
        {
            try { col.Evt_OnWeaponStanceSwitchSuccess -= handler; } catch { /* 旧游戏对象已销毁时允许摘线失败，代次已作废 */ }
        }
    }

    static void SubscribePawnChange()
    {
        try
        {
            var world = WkUtils.GetWorld();
            if (world == null) return;
            var col = BPS_EventCollectionCS.GetLocal(world);
            if (col == null) return;
            if (ReferenceEquals(col, _pawnEvents) && _onControlledPawnChanged != null) return;
            UnsubscribePawnChange();
            int token = _pawnGeneration;
            DelPawn handler = pawn =>
            {
                if (token == _pawnGeneration && ReferenceEquals(col, _pawnEvents))
                    OnControlledPawnChanged(pawn);
            };
            _pawnEvents = col;
            _onControlledPawnChanged = handler;
            try { col.Evt_BPS_OnControlledPawnChange += handler; }
            catch { UnsubscribePawnChange(); throw; }
        }
        catch (Exception ex) { WarnOnce("pawn-change-bind", ex); }
    }

    static void UnsubscribePawnChange()
    {
        unchecked { ++_pawnGeneration; }
        var col = _pawnEvents;
        var handler = _onControlledPawnChanged;
        _pawnEvents = null; _onControlledPawnChanged = null;
        if (col != null && handler != null)
        {
            try { col.Evt_BPS_OnControlledPawnChange -= handler; } catch { }
        }
    }

    static void OnControlledPawnChanged(APawn pawn)
    {
        if (!_started) return;
        try
        {
            // 角色切换通知可能乱序。仅用当前操控对象对账，迟到的旧对象不能拆掉新订阅。
            BindCurrentPawn();
        }
        catch (Exception ex) { WarnOnce("pawn-change", ex); }
    }

    static void OnSuccess(int token)
    {
        if (!_started || token != _generation) return;
        var pawn = _pawn;
        if (pawn == null || pawn.IsDestroyed) return;
        try
        {
            if (!ReferenceEquals(WkUtils.GetControlledPawn(), pawn)) return;
            if (!GameState.IsInGame) return;
            var next = ReadStance();
            if (!next.HasValue) return;
            if (!_baseline.HasValue)
            {
                _baseline = next;
                A11yLog.Info($"[棍式] 首次成功事件只补基线={StanceName(next.Value)}，不朗读");
                return;
            }
            if (_baseline.Value == next.Value) return;   // 重复成功 / 未真正改变 / 迟到旧通知

            _baseline = next;
            if (next.Value is Stance.Heavy or Stance.Prop or Stance.Poke)
                Changed?.Invoke(next.Value);
        }
        catch (Exception ex) { WarnOnce("success", ex); }
    }

    static Stance? ReadStance()
    {
        try { return GSG.GamePlayer?.Actor?.Wear?.Stance; }
        catch { return null; }
    }

    internal static string StanceName(Stance stance) => stance switch
    {
        Stance.Heavy => "劈棍",
        Stance.Prop => "立棍",
        Stance.Poke => "戳棍",
        _ => "未知",
    };

    static void WarnOnce(string stage, Exception ex)
    {
        if (_warned) return;
        _warned = true;
        try { A11yLog.Warning($"[棍式] 事实观察异常（{stage}，同类只记首次）: {ex.GetType().Name}: {ex.Message}"); } catch { }
    }
}
