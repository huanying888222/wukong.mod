using ArchiveB1;
using WkAccess.A11y;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod.Features.Control;

/// <summary>
/// 第 42 项：把“游戏已切换成功的棍式”变成一条现有读屏出口的短播报。
///
/// <para>本类只做策略：只接受 <see cref="PlayerStanceFacts"/> 核实过的新棍式，
/// 只念“劈棍 / 立棍 / 戳棍”原文，不带前缀、不叠加其他声音，不读写游戏状态。
/// 朗读暂走现有 <see cref="A11yTolk.Speak"/>；独立调用点留在 <see cref="Speak"/>，
/// 后续若做副语音只替换这一处。本类没有队列、定时器、线程或轮询。</para>
/// </summary>
internal static class StanceSwitchSpeech
{
    static bool _started;
    static Action<Stance>? _onChanged;

    internal static bool Started => _started;

    /// <summary>订阅方在事实观察启动前调用；重复调用不叠加。</summary>
    internal static void Start()
    {
        if (_started) return;
        _started = true;
        _onChanged = OnStanceChanged;
        PlayerStanceFacts.Changed += _onChanged;
    }

    /// <summary>卸载 / 热重载先停本策略；只退自己保存的委托，不伸手清空发布者。</summary>
    internal static void Stop()
    {
        var handler = _onChanged;
        _onChanged = null;
        _started = false;
        if (handler != null) PlayerStanceFacts.Changed -= handler;
    }

    static void OnStanceChanged(Stance stance)
    {
        if (!_started) return;
        var text = TextFor(stance);
        if (text == null) return;
        try { Speak(text); }
        catch (Exception ex)
        {
            // 读屏异常不能反向打断游戏/手势，更不能把失败当成功补念。
            try { A11yLog.Warning($"[棍式] 播报出口异常: {ex.GetType().Name}: {ex.Message}"); } catch { }
        }
    }

    static string? TextFor(Stance stance) => stance switch
    {
        Stance.Heavy => "劈棍",
        Stance.Prop => "立棍",
        Stance.Poke => "戳棍",
        _ => null,
    };

    /// <summary>独立调用点：现有读屏出口、即时、原文、无额外修饰。将来副语音只换这里。</summary>
    static void Speak(string text) => A11yTolk.Speak(text, interrupt: true);
}
