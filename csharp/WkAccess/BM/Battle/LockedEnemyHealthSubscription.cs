using WkAccess.A11y;

namespace WkAccess.BM.Battle;

/// <summary>
/// AD659-49：只为一只活敌绑定原生 BUC_AttrContainer 的变更通知。
/// 反编译已确认 GSBindList 的索引器先写入 ValueList 再调用 OnSetIdxValue，
/// 所以回调里读取的是新值；通知覆盖全部属性，先按 Hp/HpMax 名称过滤。没有定时器或主动读取循环。
/// </summary>
internal sealed class LockedEnemyHealthSubscription
{
    static readonly int HpId = (int)EBGUAttrFloat.Hp;
    static readonly int HpMaxId = (int)EBGUAttrFloat.HpMax;

    readonly AActor _target;
    readonly BUC_AttrContainer _container;
    readonly Action<LockedEnemyHealthSubscription, AActor, float, float> _onSample;
    Action<int, float, float>? _handler;
    bool _active;

    LockedEnemyHealthSubscription(AActor target, BUC_AttrContainer container,
        Action<LockedEnemyHealthSubscription, AActor, float, float> onSample)
    {
        _target = target;
        _container = container;
        _onSample = onSample;
    }

    internal AActor Target => _target;

    /// <summary>绑定失败（容器空、绑定抛错或半途失败）时撤回已装的同一个委托，绝不留轮询备路。</summary>
    internal static LockedEnemyHealthSubscription? TryBind(AActor target,
        Action<LockedEnemyHealthSubscription, AActor, float, float> onSample)
    {
        if (target == null || target.IsDestroyed) return null;
        BUC_AttrContainer? container;
        try { container = BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(target); }
        catch (Exception ex)
        {
            A11yLog.Warning("[锁敌血量] 读取敌人属性容器异常: " + ex.GetType().Name);
            return null;
        }
        if (container == null) return null;

        var subscription = new LockedEnemyHealthSubscription(target, container, onSample);
        subscription._handler = (id, oldValue, newValue) => subscription.OnNativeChanged(id);
        try { container.BindOneValueChanged(subscription._handler); }
        catch (Exception ex)
        {
            try { container.UnBindOneValueChanged(subscription._handler); }
            catch (Exception cleanup) { A11yLog.Warning("[锁敌血量] 绑定半途失败后的撤回也失败: " + cleanup.GetType().Name); }
            subscription._handler = null;
            A11yLog.Warning("[锁敌血量] 属性通知绑定失败: " + ex.GetType().Name);
            return null;
        }
        subscription._active = true;
        return subscription;
    }

    /// <summary>读同一容器里当前两项值；失败不当成零血或满血。</summary>
    internal bool TryRead(out float hp, out float max)
    {
        hp = 0f;
        max = 0f;
        try
        {
            hp = _container.GetFloatValue(EBGUAttrFloat.Hp);
            max = _container.GetFloatValue(EBGUAttrFloat.HpMax);
            return true;
        }
        catch { return false; }
    }

    /// <summary>先关活门再退订；即便原生发布者忽略移除，迟到委托也不会再交给策略。</summary>
    internal void Unbind()
    {
        _active = false;
        var handler = _handler;
        _handler = null;
        if (handler == null) return;
        try { _container.UnBindOneValueChanged(handler); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 退订属性通知失败: " + ex.GetType().Name); }
    }

    void OnNativeChanged(int attrId)
    {
        if (!_active || (attrId != HpId && attrId != HpMaxId)) return;
        if (!TryRead(out float hp, out float max)) return;
        // 策略层可能在这里要求死亡退订；异常不能穿过游戏自己的属性发布者。
        try { _onSample(this, _target, hp, max); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 血量通知处理异常: " + ex.GetType().Name); }
    }
}
