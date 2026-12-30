using WkAccess.A11y;
using WkAccess.BM.Navigation;
using WkAccess.Core.Navigation;
using WkAccess.Speech;

namespace WkAccess.Navigation;

// The next point has passed the route follower's support and obstruction checks.
// Never point the sound through the next turn.
internal sealed class GameRouteGuidance
{
    readonly GuidanceCues _cues;
    BeaconCadence _beat;
    long _logAfter;
    internal GameRouteGuidance(RouteContext context) => _cues = new(context.Post);
    internal void Follow(WorldPoint feet, WorldPoint next, Grade grade, double yaw, bool enabled)
    {
        _cues.Update(grade);
        if (!enabled || NavigationBeacon.BeaconVolume <= 0)
        {
            if (_beat.Pause()) SpatialBeep.StopDedicated();
            _beat = default;
            return;
        }
        if (feet.BearingTo(next, yaw) is not double angle)
        {
            if (_beat.Pause()) SpatialBeep.StopDedicated();
            return;
        }
        long now = MonotonicClock.SharedNow;
        if (!_beat.Due(now)) return;
        int interval = NavigationBeacon.BeaconIntervalMs;
        bool submitted = SpatialBeep.TryPlaySampleDedicated(angle, feet.DistanceTo(next));
        long gap = _beat.Submitted(now, interval, submitted);
        if ((!submitted || gap > interval + 150) && now >= _logAfter)
        {
            A11yLog.Info(submitted ? $"[导航信标] 恢复提交，间隔{gap}毫秒，设置{interval}毫秒" :
                "[导航信标] 音频通道未接收，等待下次有效方向");
            _logAfter = now + 2000;
        }
    }
    internal void Turn(string? words) => _cues.Turn(words);
    internal object BeginRoute()
    {
        ResetRoute();
        SpatialBeep.StopMarkerDedicated();
        return new object();
    }
    internal void Hold() => Suspend();
    internal void Suspend()
    {
        _cues.Update(Grade.Unknown);
        _cues.Turn(null);
        if (_beat.Pause()) SpatialBeep.StopDedicated();
    }
    internal void ResetRoute() { Suspend(); _cues.Reset(); _beat = default; _logAfter = 0; }
}
