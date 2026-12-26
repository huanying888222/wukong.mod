namespace WkAccess.A11yMod;

/// <summary>仅用于声音菜单识别的两个剧情提示音标号；不是剧情播放器，也不替代学生 1 的 StoryCue。</summary>
internal enum StoryMenuCue { Start = 0, End = 1 }

/// <summary>
/// 学生 1 的 StorySounds 接入声音菜单的最小端口。全部是清单约定的既有语义：
/// 读/写单项开关与音量、显式试听、只清试听。实现由剧情音模块或联合接线提供，不在这里播放任何声音。
/// </summary>
internal interface IStoryCueMenuPort
{
    bool IsEnabled(StoryMenuCue cue);
    int Volume(StoryMenuCue cue);
    void SetEnabled(StoryMenuCue cue, bool enabled);
    void SetVolume(StoryMenuCue cue, int volume);
    void Preview(StoryMenuCue cue);
    void StopPreview();
}

/// <summary>
/// AD659 第 41 项 / 交接约定「剧情音与声音菜单」：剧情两项的状态和试听出口完全委托给约定接口。
/// 未绑定端口时只保留一份独立的菜单状态，使单组离线可验证管理和持久化；它不产生剧情音，
/// 也不得被当成学生 1 的 StorySounds。联合接线必须在设置加载前 Bind 真正的剧情端口。
/// </summary>
internal static class StoryCueMenu
{
    static readonly object Gate = new object();
    static IStoryCueMenuPort? _port;
    static readonly bool[] FallbackEnabled = { true, true };
    static readonly int[] FallbackVolume = { 100, 100 };

    internal static void Bind(IStoryCueMenuPort? port)
    {
        lock (Gate) _port = port;
    }

    internal static bool IsBound { get { lock (Gate) return _port != null; } }

    internal static void ResetFallbackForConfigLoad()
    {
        lock (Gate)
        {
            if (_port != null) return;
            FallbackEnabled[0] = FallbackEnabled[1] = true;
            FallbackVolume[0] = FallbackVolume[1] = 100;
        }
    }

    internal static bool IsEnabled(StoryMenuCue cue)
    {
        lock (Gate)
        {
            int i = (int)cue;
            return _port != null ? _port.IsEnabled(cue) : FallbackEnabled[i];
        }
    }

    internal static int Volume(StoryMenuCue cue)
    {
        lock (Gate)
        {
            int i = (int)cue;
            return _port != null ? _port.Volume(cue) : FallbackVolume[i];
        }
    }

    internal static void SetEnabled(StoryMenuCue cue, bool enabled)
    {
        lock (Gate)
        {
            if (_port != null) { _port.SetEnabled(cue, enabled); return; }
            FallbackEnabled[(int)cue] = enabled;
        }
    }

    internal static void SetVolume(StoryMenuCue cue, int volume)
    {
        int clamped = Math.Max(0, Math.Min(100, volume));
        lock (Gate)
        {
            if (_port != null) { _port.SetVolume(cue, clamped); return; }
            FallbackVolume[(int)cue] = clamped;
        }
    }

    internal static void Preview(StoryMenuCue cue)
    {
        IStoryCueMenuPort? port;
        lock (Gate) port = _port;
        port?.Preview(cue);
    }

    internal static void StopPreview()
    {
        IStoryCueMenuPort? port;
        lock (Gate) port = _port;
        port?.StopPreview();
    }
}
