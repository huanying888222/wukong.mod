using System.Collections.Generic;

namespace WkAccess.BM.Features.Control;

/// <summary>
/// 攻击预警的两本色账：全局响铃闸与「同一只怪同一次起手」的响铃上限。
/// <para><b>2026-12-24（模块化重构·Control 第二步）</b>：从
/// <see cref="WkAccess.BM.Battle.AttackAlertMonitor"/> 的 <c>PassBellGate</c> /
/// <c>PassSkeletonCastCap</c> 原样抽出，判据、比较符、账本形状与调用时机一个字没改
/// （<c>now - last &lt; gateMs</c> 才算撞车；上限用 <c>&gt;=</c> 判满；计数只在真放行时 +1）。
/// <para>抽出的目的：这两条是纯时间/计数规则，不该和事件订阅、动画钟、TTS 搅在一个 1400 行文件里；
/// 单独的离线场景能用可控时钟精确打 349/350/351 与「同招第 N 声」的边界。</para>
/// <para>读游戏事实（起手事件、montage、距离）仍在 AttackAlertMonitor；这里只决定「这一声放不放」。</para>
/// </summary>
public static class ControlAlertGate
{
    /// <summary>全局响铃闸：距离上次放行不足 <paramref name="gateMs"/> 时返回 false（本次被吞），
    /// 否则记下本次时刻并返回 true。与旧 <c>PassBellGate</c> 完全同式。</summary>
    public static bool PassGlobal(ref long lastMs, long nowMs, long gateMs)
    {
        if (nowMs - lastMs < gateMs) return false;
        lastMs = nowMs;
        return true;
    }

    /// <summary>「同一只怪（<paramref name="key"/>）同一次起手（<paramref name="castTick"/>）最多响
    /// <paramref name="max"/> 声」：满了返回 false 且不涨计数；新起手重新从 1 记；放行才 +1。
    /// 与旧 <c>PassSkeletonCastCap</c> 完全同式。</summary>
    public static bool PassCastCap(Dictionary<long, (long Cast, int Count)> rings, long key, long castTick, int max)
    {
        if (rings.TryGetValue(key, out var e) && e.Cast == castTick)
        {
            if (e.Count >= max) return false;
            rings[key] = (castTick, e.Count + 1);
            return true;
        }
        rings[key] = (castTick, 1);
        return true;
    }
}
