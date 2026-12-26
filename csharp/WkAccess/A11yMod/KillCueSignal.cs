namespace WkAccess.A11yMod;

/// <summary>
/// DefeatSpeaker 到第 50 项策略的唯一窄门。DefeatSpeaker 仍只订原来那一个
/// Evt_BGW_BeKilled；这里不是游戏事件集，也不新增订阅。未接线/未 Start 时 Handler 为空，
/// 旧的击杀分支完全照原样执行。registration 是 DefeatSpeaker 本轮订阅的代号，用来拒绝旧回调。
/// </summary>
internal static class KillCueSignal
{
    internal static Action<AActor, AActor, int>? Handler;

    internal static void Submit(AActor victim, AActor killer, int registration)
    {
        var handler = Handler;
        if (handler != null) handler(victim, killer, registration);
    }
}
