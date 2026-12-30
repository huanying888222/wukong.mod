using System.Diagnostics;
using b1.Plugins.XeFGBlueprint;
using UnrealEngine.Plugins.StreamlineBlueprint;
using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.BM.UI;

/// <summary>
/// F3「读屏与性能」。沿用游戏输入帧事件和原有整秒播报。只有主动查询或确认本秒需要朗读时
/// 才像 UIBenchMark.OnUIPageTickImpl 一样检查插帧；未启用时使用本地窗口采样。
/// </summary>
public static class FpsSpeaker
{
    const string T = "[帧率]";

    /// <summary>统计窗口（秒）。半秒在 60 帧下约 30 帧样本，误差一两帧以内。</summary>
    const float WindowSec = 0.5f;

    /// <summary>查询时，当前这段至少攒了这么多秒才拿它当准数（否则用上一次满窗快照）。</summary>
    const float MinPartialSec = 0.2f;

    static float _sum;      // 本窗口累计帧时间（秒）
    static int _frames;     // 本窗口帧数
    static float _fps;      // 上一次满窗算出来的帧率

    // ── 实时播报：整秒网格 ────────────────────────────────────────────

    /// <summary>一个整秒 = 多少个 <see cref="Stopwatch"/> tick（本机约 1000 万，取机器自己的频率，不写死）。</summary>
    static readonly long RtOneSec = Stopwatch.Frequency;

    /// <summary>网格的走针。开关打开那一刻重启，之后只读、不重启（重启就漂了）。</summary>
    static readonly Stopwatch _rtSw = Stopwatch.StartNew();

    static bool _rtOn;               // 开关
    static int _rtFrames;            // 本格已数帧数
    static long _rtWindowTicks;      // 本格起点（以 _rtSw 的 ElapsedTicks 记）
    static int _rtGrid;              // 第几格（只用于日志对账）
    static bool _rtSilent;           // 上一格是不是被范围闸挡下了（只在变化时记日志）
    static string _rtSilentWhy = "";

    /// <summary>F3 实时播报开关。
    /// 打开/关闭都把网格归零重走：第一格从"开启那一刻"起算，所以开启后约 1 秒才出第一个数。</summary>
    public static bool Realtime
    {
        get => _rtOn;
        set
        {
            if (_rtOn == value) return;
            _rtOn = value;
            _rtSw.Restart();
            _rtWindowTicks = 0;
            _rtFrames = 0;
            _rtGrid = 0;
            _rtSilent = false;
            _rtSilentWhy = "";
            A11yLog.Info(value ? $"{T} 实时播报开" : $"{T} 实时播报关");
        }
    }

    /// <summary>每帧一次（<c>GameFrameTickPatch.H_Frame</c> 转进来）。只做一次加法，开销可忽略。</summary>
    public static void OnFrame(float delta)
    {
        // 暂停/切图的超大 delta 不算进窗口（那一下不是"帧率低"，是根本没在出帧）
        if (delta > 0f && delta <= 1f)
        {
            _sum += delta;
            _frames++;
            if (_sum >= WindowSec)
            {
                _fps = _frames / _sum;
                _sum = 0f;
                _frames = 0;
            }
        }
        if (_rtOn) RealtimeFrame(delta);
#if !WKA_STABLE || WKA_DEV_PERF
        PerfRecorder.OnFrame(delta);   // F4 性能录制（2026-11-29）：关着就是一次布尔判断；稳定版不编译
#endif
    }

    static bool _warned;
    static float PresentedFps(float sampled)
    {
        if (!FThreading.IsInGameThread()) return sampled;
        try
        {
            float frames;
            if (UStreamlineLibraryDLSSG.GetDLSSGMode() == EUStreamlineDLSSGMode.On)
                UStreamlineLibraryDLSSG.GetDLSSGFrameTiming(out frames, out _);
            else if (IConsoleManager.Get().FindConsoleVariable("r.FidelityFX.FI.FrameIndex")?.GetInt() > 0)
                frames = UGSE_SystemSettingsFuncLib.GetCurrentFPS() * 2f;
            else if (UXeFGBlueprintLibrary.GetXeFGMode() == EXeFGMode.On)
                frames = UXeFGBlueprintLibrary.GetCurrentFPS();
            else return sampled;
            return frames > 0f && frames < float.PositiveInfinity ? frames : sampled;
        }
        catch (Exception ex)
        {
            if (!_warned) A11yLog.Warning($"{T} 无法核实插帧，使用逻辑帧率: {ex.GetType().Name}");
            _warned = true;
            return sampled;
        }
    }

    public static void SpeakCurrent()
    {
        try
        {
            float sec = _sum;
            float fps = PresentedFps(sec >= MinPartialSec ? _frames / sec : _fps);
            if (fps <= 0f)
            {
                A11yLog.Info($"{T} 还没有帧数据（累计 {sec:F2} 秒），本次不念");
                A11yTolk.Speak("暂无帧率数据", interrupt: true, bypassSuppress: true);
                return;
            }

            float avgMs = 1000f / fps;
            A11yLog.Info($"{T} 播报：{fps:F0} 帧（窗口 {sec:F2} 秒、平均每帧 {avgMs:F1} 毫秒）");
            A11yTolk.Speak($"{fps:F0}帧", interrupt: true, bypassSuppress: true);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"{T} 播报异常: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>热重载/卸载收尾（<c>ModMain.DeInit</c> 调）：关掉实时播报、清计数，
    /// 免得旧程序集留着一个"开着"的开关继续念。</summary>
    public static void Stop()
    {
        _rtOn = _warned = false;
        _sum = _fps = _frames = 0;
        _rtFrames = 0;
        _rtWindowTicks = 0;
        _rtGrid = 0;
        _rtSilent = false;
        _rtSilentWhy = "";
    }

    /// <summary>实时网格的一帧（只在开关打开时走）。
    /// 走到整秒边界就在这一帧开口——这就是"跟着游戏帧走"：误差 ≤1 帧（60 帧约 16ms）。</summary>
    static void RealtimeFrame(float delta)
    {
        // 超长帧（加载/切图/暂停回来）：这一格作废，格点重新对齐，绝不把"这一格只有 1 帧"念出去
        if (delta > 1f)
        {
            _rtFrames = 0;
            _rtWindowTicks = _rtSw.ElapsedTicks;
            return;
        }

        _rtFrames++;
        long elapsed = _rtSw.ElapsedTicks - _rtWindowTicks;
        if (elapsed < RtOneSec) return;

        // 按"整秒数"推进格点（不是"念完再等一秒"）：卡顿之后时间点也不会越走越歪
        long steps = elapsed / RtOneSec;
        _rtWindowTicks += steps * RtOneSec;
        int n = _rtFrames;
        _rtFrames = 0;
        _rtGrid++;
        Announce(n, elapsed);
    }

    /// <summary>念一格：范围闸 + 开口。整段包一层 try/catch——这段跑在游戏的每帧泵里，
    /// 异常逃出去会污染游戏的 tick（全类只有这一处 try，不是套娃）。</summary>
    static void Announce(int frames, long elapsedTicks)
    {
        try
        {
            string why = "";
            if (!GameWindow.IsForeground() || !GameState.IsInGame || MenuGate.OffBattleMain(out why))
            {
                if (!_rtSilent)
                {
                    _rtSilent = true;
                    _rtSilentWhy = !GameWindow.IsForeground() ? "游戏窗口不在前台"
                                 : !GameState.IsInGame ? "非游戏内"
                                 : why;
                    A11yLog.Info($"{T} 实时 {frames} 不念：{_rtSilentWhy}"
                                 + "（开关保持，回到战斗主界面自动继续）");
                }
                return;
            }
            if (_rtSilent)
            {
                _rtSilent = false;
                A11yLog.Info($"{T} 实时播报恢复（{_rtSilentWhy} 已解除）");
            }

            frames = (int)Math.Round(PresentedFps(frames));
            double ms = elapsedTicks * 1000.0 / Stopwatch.Frequency;
            A11yLog.Info($"{T} 实时 {frames}（窗口 {ms:F1}ms、第 {_rtGrid} 格）");
            A11yTolk.Speak(frames.ToString(), interrupt: true, bypassBannerHold: true);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"{T} 实时播报异常: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
