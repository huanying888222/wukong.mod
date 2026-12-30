using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Assist;

namespace WkAccess.BM.Battle;

/// <summary>
/// 战斗伤害事件监听：订阅 BGW_EventCollection.Evt_BGW_BeHurt（游戏线程回调），
/// 转发给 BattleSpeaker（合并窗口播报）。
/// 信号验证结论（2026-08-04 实测）：BBC 行为卡事件（Evt_BBC_OnMonsterBeHurted /
/// OnPlayerBeHurted）在客户端不触发；Evt_BGW_BeHurt 双向覆盖：
///   被击者=玩家 → 受击；攻击者=玩家 → 打怪。
/// </summary>
public static class BattleDamageMonitor
{
    static BGW_EventCollection? _events;
    static bool _subscribed;

    /// <summary>秒怪开关（2026-08-11 用户需求：Ctrl+D 切换）。默认关闭 = 正常游戏；
    /// 开启后命中即秒（小怪/Boss/精英一律），跑图不被战斗耽误；关掉不跳剧情。
    /// <b>2026-12-11 起「调试版专有」</b>：正式版 v1.0.0 不要这个功能（用户口径「正式版的 MOD 不需要
    /// 秒怪，其他的可以保留」），`WKA_STABLE` 下本字段、置位函数、<see cref="TryOneHitKill"/> 与菜单条目
    /// 整块不编译。玩家版的 OnBeHurt 只做播报、战斗追踪与闪避诊断。</summary>
#if !WKA_STABLE
    public static bool OneHitKillEnabled;
#endif

    /// <summary>伤害事件订上了没有（2026-10-12 性能改造 §0.3：供 2 秒心跳做"订上就不再每 2 秒重试"的闸）。</summary>
    public static bool Subscribed => _subscribed;

    /// <summary>尝试订阅（与 SceneMonitor/EnemyTracker 同模式：由场景 tick 反复调用，内部防重）。
    /// 注意：本方法在游戏线程被调用（订阅事件、挂钩子都要求游戏线程）。</summary>
    public static void TryInit(UObject context)
    {
        if (_subscribed) return;
        try
        {
            _events = BGW_EventCollection.Get(context);
            if (_events == null) return;

            _events.Evt_BGW_BeHurt += OnBeHurt;
            _subscribed = true;

            A11yLog.Debug("[BattleDamageMonitor] ✅ 伤害事件订阅完成");
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[BattleDamageMonitor] 订阅失败: {ex.Message}");
        }
    }

    public static void Stop()
    {
        if (_events != null)
        {
            try
            {
                _events.Evt_BGW_BeHurt -= OnBeHurt;
            }
            catch { }
        }
        _events = null;
        _subscribed = false;

#if !WKA_STABLE
        if (OneHitKillEnabled)
            A11yLog.Info("[BattleDamageMonitor] 热重载复位：秒怪开关已关闭");
        OneHitKillEnabled = false;
#endif
    }

    /// <summary>按受击者与攻击者分流游戏结算事件。只有玩家正伤害进入闪避诊断。</summary>
    static void OnBeHurt(AActor victim, AActor attacker, float dmg)
    {
        try
        {
            var player = WkUtils.GetControlledPawn();
            bool hasPlayer = player != null && !player.IsDestroyed;
            if (!hasPlayer) return;

            if (ReferenceEquals(victim, player))
            {
                BattleSpeaker.OnPlayerDamage(dmg, attacker);
                PerfectDodge.NotePlayerDamage(dmg);
                return;
            }
            if (ReferenceEquals(attacker, player))
            {
                BattleSpeaker.OnMonsterDamage(dmg, victim);
                // 2026-11-05：战斗追踪拿这里当"我此刻在打谁"的唯一凭据（见 CombatTracker 类注释 ⑩）。
                // 只是记账，不拦伤害、不改血量；开关关着时那边第一句就 return。
                CombatTracker.NotePlayerHit(victim, dmg);
#if !WKA_STABLE
                TryOneHitKill(victim);   // 正式版 v1.0.0 起没有秒怪，这一行不编译
#endif
            }
        }
        catch { }
    }

    /// <summary>秒怪开关设置（设置菜单/快捷键共用入口；快捷键切换 = Set(!当前值)）。</summary>
#if !WKA_STABLE
    public static void SetOneHitKill(bool on) => OneHitKillEnabled = on;
#endif

    /// <summary>一棍秒怪（2026-08-11 用户需求：跑图效率）：命中即把目标血量归零，
    /// 小怪/Boss/精英一律秒（用户定稿"一棍下去就秒了"，不分敌种）。
    /// 原理：BGUSetAttrValue 设 Hp=0 → 游戏血量判定自动触发死亡。教学序章不生效。
    /// Ctrl+D 开关（OneHitKillEnabled）——关闭时完全正常游戏（不跳剧情）。
    /// <b>2026-12-11 起「调试版专有」</b>：正式版 v1.0.0 不含本方法（见字段处注释）。</summary>
#if !WKA_STABLE
    static void TryOneHitKill(AActor victim)
    {
        try
        {
            if (!OneHitKillEnabled) return;
            if (GameState.IsTutorialMap) return;
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(victim);
            if (bar == null || bar.IsDead) return;
            BGUFunctionLibraryCS.BGUSetAttrValue(victim, EBGUAttrFloat.Hp, 0f);
            A11yLog.Info($"[OneHitKill] 秒杀: {victim.GetName()}");
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[OneHitKill] 异常: {ex.Message}");
        }
    }
#endif
}
