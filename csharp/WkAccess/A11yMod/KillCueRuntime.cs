using NAudio.Wave;
using WkAccess.A11y;
using WkAccess.A11yMod.Features.Battle;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 50 项的组合点：只接 DefeatSpeaker 的既有回调窄门，确认本轮 Subscribe 代号，
/// 让 BM 读事实、A11yMod 判一次、A11y 的独立声道发声。Start/Stop 幂等且同步；
/// 不注册新游戏事件，没有定时器、帧任务、轮询、线程或复查写入。
/// </summary>
internal static class KillCueRuntime
{
    static readonly object Gate = new object();
    static bool _active;
    static int _generation;
    static Action<AActor, AActor, int>? _handler;
    static KillCuePolicy? _policy;

    internal static bool Active { get { lock (Gate) return _active; } }
    internal static int PolicySeenCount { get { lock (Gate) return _policy?.SeenCount ?? 0; } }

    /// <summary>ModMain.Init 调用；重复调用先完整停止上一轮。factory 仅供离线检查替换输出设备。</summary>
    internal static void Start(string modDir, Func<IWavePlayer>? factory = null)
    {
        Stop();
        var policy = new KillCuePolicy();
        Action<AActor, AActor, int> handler =
            (victim, killer, registration) => OnSignal(policy, victim, killer, registration);
        KillCueAudio.Start(modDir, factory);
        lock (Gate)
        {
            _policy = policy;
            _handler = handler;
            _active = true;
            _generation++;
            KillCueSignal.Handler = handler;
        }
        A11yLog.Info("[KillCue] 已启动（沿用 DefeatSpeaker 的原生击杀事件，独立声道）");
    }

    /// <summary>ModMain.DeInit 调用；先关闸退窄门，再清本场景账、释放设备。重复/未启动时安全。</summary>
    internal static void Stop()
    {
        KillCuePolicy? policy;
        lock (Gate)
        {
            _active = false;
            _generation++;
            var handler = _handler;
            _handler = null;
            if (handler != null && ReferenceEquals(KillCueSignal.Handler, handler)) KillCueSignal.Handler = null;
            policy = _policy;
            _policy = null;
        }
        policy?.Reset();
        KillCueAudio.Stop();
    }

    static void OnSignal(KillCuePolicy owner, AActor victim, AActor killer, int registration)
    {
        KillCuePolicy? policy;
        int generation;
        lock (Gate)
        {
            if (!_active || _policy == null || !ReferenceEquals(owner, _policy)) return;
            policy = _policy;
            generation = _generation;
        }
        try
        {
            // 只有当前这一轮 DefeatSpeaker 真正订上的委托才可信；Stop 后或重订后旧闭包都过不了。
            if (registration <= 0 || registration != DefeatSpeaker.CallbackRegistration) return;
            KillCueObservation? observed = KillCueFacts.Observe(victim, killer, registration);
            if (!observed.HasValue) return;
            lock (Gate)
            {
                if (!_active || generation != _generation || !ReferenceEquals(policy, _policy)) return;
                if (!policy.Observe(observed.Value, KillCueSettings.Enabled)) return;
                KillCueAudio.Submit(observed.Value.Azimuth);
            }
        }
        catch (Exception ex)
        {
            // 新功能任何异常都只影响这一声；DefeatSpeaker 的旧分支在其调用点之后照常继续。
            A11yLog.Warning($"[KillCue] 回调隔离异常: {ex.GetType().Name}");
        }
    }
}
