using WkAccess.A11y;

using WkAccess.BM.Battle;

namespace WkAccess.A11yMod.Features.Control;

/// <summary>
/// 攻击预警的方向音与文字兜底（原件是 <see cref="WkAccess.BM.Battle.AttackAlertMonitor"/> 里
/// 三处重复的 <c>if (SpatialBeep.IsReady) SpatialBeep.PlayDodge(az, dist); else A11yTolk.Speak(...)</c>）。
/// <para><b>2026-12-24（模块化重构·Control 第二步）</b>：收成两个入口，音色、声道、打断方式、
/// 兜底文字与调用时机都逐字保留——「躲」（红圈/弹道表/弹波）和「它动了」（位移窗）两句不同，
/// 所以分成两个方法而不是带字符串参数。</para>
/// <para>HRTF 未就绪时<b>当场</b>朗读兜底文字（打断式），不进任何延后队列：这是时效性要求，
/// 不因为归档到单独文件而改变。</para>
/// </summary>
internal static class ControlAlertSound
{
    internal static void Install()
    {
        AttackAlertMonitor.DodgeAlert = Dodge;
        AttackAlertMonitor.MoveAlert = Move;
    }

    /// <summary>「躲」：有 HRTF 就走方向音，没就绪就立刻念「躲」。</summary>
    public static void Dodge(double azimuth, double distance)
    {
        if (SpatialBeep.IsReady) SpatialBeep.PlayDodge(azimuth, distance);
        else A11yTolk.Speak("躲", interrupt: true);
    }

    /// <summary>位移窗的提前提示：同一条共享声道与音色，兜底念「它动了」。</summary>
    public static void Move(double azimuth, double distance)
    {
        if (SpatialBeep.IsReady) SpatialBeep.PlayDodge(azimuth, distance);
        else A11yTolk.Speak("它动了", interrupt: true);
    }
}
