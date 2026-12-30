using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 41 项的统一收尾：只停本次试听，不调用任何 StopWorld、不改变开关、不停止实战声道。
/// 每一路自行保存归属，某一类的清理失败也不影响其他声道。
/// </summary>
internal static class SoundMenuPreview
{
    internal static void Stop()
    {
        ResidentAudio.Clear(AudioLane.Preview);
        try { SpatialBeep.StopPreview(); }
        catch (Exception ex) { A11yLog.Warning($"[SoundMenu] 停止空间试听异常: {ex.GetType().Name}"); }
        try { EnemyHealthAlerts.StopPreview(); }
        catch (Exception ex) { A11yLog.Warning($"[SoundMenu] 停止敌人血量试听异常: {ex.GetType().Name}"); }
        try { EnemyRadarAudio.StopPreview(); }
        catch (Exception ex) { A11yLog.Warning($"[SoundMenu] 停止雷达试听异常: {ex.GetType().Name}"); }
        try { KillCueAudio.ClearPreviewVoices(); }
        catch (Exception ex) { A11yLog.Warning($"[SoundMenu] 停止击杀试听异常: {ex.GetType().Name}"); }
        try { StoryCueMenu.StopPreview(); }
        catch (Exception ex) { A11yLog.Warning($"[SoundMenu] 停止剧情试听异常: {ex.GetType().Name}"); }
    }
}
