namespace WkAccess.A11y;

internal enum StoryCue { Start, End }

/// <summary>开始、结束与设置页提示音分轨。只用本模组随包的两段声音。</summary>
internal static class StorySounds
{
    internal const int DefaultVolume = 100;
    private static AudioLane Lane(int index) => AudioLane.StoryStart + index;
    private static readonly object Gate = new();
    private static readonly bool[] Enabled = { true, true };
    private static readonly int[] Volumes = { DefaultVolume, DefaultVolume };
    private static readonly NarrationAudio.Clip?[] Clips = new NarrationAudio.Clip?[2];
    private static int _preview = -1;
    private static NarrationAudio.Clip.Cursor? _previewVoice;

    /// <summary>只读入 wav；保留当前开关/音量，不在此处自动播放。重复调用先停掉上一轮输出。</summary>
    internal static void Init(string modDir)
    {
        lock (Gate)
        {
            StopLocked();
            for (int i = 0; i < Clips.Length; i++)
            {
                Clips[i] = null;
                string file = i == (int)StoryCue.Start ? "cine_start.wav" : "cine_end.wav";
                try { Clips[i] = NarrationAudio.Clip.Load(Path.Combine(modDir, "sounds", file)).ForMix(); }
                catch (Exception ex) { Warn("load:" + file, ex); }
            }
        }
    }

    internal static bool IsEnabled(StoryCue cue) { lock (Gate) return Enabled[(int)cue]; }
    internal static int Volume(StoryCue cue) { lock (Gate) return Volumes[(int)cue]; }

    internal static void SetEnabled(StoryCue cue, bool on)
    {
        int index = (int)cue;
        lock (Gate)
        {
            Enabled[index] = on;
            if (!on) ResidentAudio.Clear(Lane(index));
        }
    }

    internal static void SetVolume(StoryCue cue, int value)
    {
        int index = (int)cue;
        lock (Gate)
        {
            int clamped = Math.Max(0, Math.Min(100, value));
            Volumes[index] = clamped;
            if (clamped != 0) return;
            ResidentAudio.Clear(Lane(index));
            if (_preview == index) ClearPreviewLocked();
        }
    }

    internal static void Play(StoryCue cue, bool preview = false)
    {
        int index = (int)cue;
        if (index < 0 || index > 1) return;
        lock (Gate)
        {
            if (!preview && !Enabled[index]) return;
            if (Volumes[index] == 0)
            {
                if (preview && _preview == index) ClearPreviewLocked();
                return;
            }
            if (Clips[index] is not { } clip) return;
            if (preview) ClearPreviewLocked();
            var voice = clip.Player(Volumes[index] / 100f);
            if (ResidentAudio.Submit(preview ? AudioLane.Preview : Lane(index), voice) && preview)
            {
                _previewVoice = voice;
                _preview = index;
            }
        }
    }

    /// <summary>清理提示音，旁白与共享设备各自由所属生命周期清理。</summary>
    internal static void Stop()
    {
        lock (Gate) StopLocked();
    }

    /// <summary>设置页离开试听/收起预览时只清试听声道；不碰正在播放的开始音或结束音。</summary>
    internal static void ClearPreview()
    {
        lock (Gate) ClearPreviewLocked();
    }

    private static void ClearPreviewLocked()
    {
        _preview = -1;
        ResidentAudio.ClearIf(AudioLane.Preview, _previewVoice);
        _previewVoice = null;
    }

    private static void StopLocked()
    {
        ResidentAudio.Clear(AudioLane.StoryStart);
        ResidentAudio.Clear(AudioLane.StoryEnd);
        ClearPreviewLocked();
    }

    private static void Warn(string stage, Exception ex) =>
        A11yLog.Warning($"[StoryAudio] {stage}: {ex.GetType().Name}");
}
