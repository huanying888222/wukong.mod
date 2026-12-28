using NAudio.Wave;

/// <summary>口述专用设备的离线接收器：不访问声卡，不改音量，只记录调用和实际浮点输出。</summary>
internal sealed class FakeWavePlayer : IWavePlayer
{
    internal readonly List<string> Events = new();
    internal IWaveProvider? Provider;
    internal bool ThrowInit, ThrowPlay, ThrowStop, ThrowDispose;

    public WaveFormat? OutputWaveFormat => Provider?.WaveFormat;
    public PlaybackState PlaybackState { get; private set; }
    public float Volume { get; set; } = 1f;
    public event EventHandler<StoppedEventArgs>? PlaybackStopped;

    public void Init(IWaveProvider playbackProvider)
    {
        Events.Add("init");
        if (ThrowInit) throw new InvalidOperationException("probe init");
        Provider = playbackProvider;
    }

    public void Play()
    {
        Events.Add("play");
        if (ThrowPlay) throw new InvalidOperationException("probe play");
        PlaybackState = PlaybackState.Playing;
    }

    public void Pause()
    {
        Events.Add("pause");
        PlaybackState = PlaybackState.Paused;
    }

    public void Stop()
    {
        Events.Add("stop");
        if (ThrowStop) throw new InvalidOperationException("probe stop");
        PlaybackState = PlaybackState.Stopped;
    }

    public void Dispose()
    {
        Events.Add("dispose");
        if (ThrowDispose) throw new InvalidOperationException("probe dispose");
        PlaybackState = PlaybackState.Stopped;
    }

    /// <summary>读包装后的 IEEE float 输出（不依赖 NAudio 旧 WaveBuffer 联合体）。</summary>
    internal float[] ReadFrames(int frames)
    {
        var provider = Provider ?? throw new InvalidOperationException("probe not initialized");
        int bytes = checked(frames * 8);
        var raw = new byte[bytes];
        int got = provider.Read(raw, 0, bytes);
        var floats = new float[got / 4];
        if (floats.Length > 0) Buffer.BlockCopy(raw, 0, floats, 0, floats.Length * 4);
        return floats;
    }

    internal float PeakOfFrames(int frames)
    {
        float peak = 0;
        foreach (float v in ReadFrames(frames)) peak = Math.Max(peak, Math.Abs(v));
        return peak;
    }

    internal Action CaptureStop(Exception? failure = null)
    {
        var callback = PlaybackStopped;
        return () => callback?.Invoke(this, new StoppedEventArgs(failure));
    }

    internal void StopSignal() => CaptureStop()();
}
