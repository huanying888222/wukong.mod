using NAudio.Wave;

namespace WkAccess.KillCueCheck;

/// <summary>模拟声卡设备（仅外部输出替身）：真正接收生产 KillCueMixer 写出的 IEEE float PCM。</summary>
internal sealed class RecordingWavePlayer : IWavePlayer
{
    internal IWaveProvider? Provider;
    internal int InitCount, PlayCount, StopCount, DisposeCount, ReadCalls;
    internal bool ThrowOnInit, ThrowOnPlay, ThrowOnDispose, ThrowOnStop;
    public PlaybackState PlaybackState { get; private set; }
    public float Volume { get; set; } = 1f;
    public WaveFormat? OutputWaveFormat => Provider?.WaveFormat;
#pragma warning disable CS0067
    public event EventHandler<StoppedEventArgs>? PlaybackStopped;
#pragma warning restore CS0067
    public void Init(IWaveProvider waveProvider)
    {
        InitCount++;
        if (ThrowOnInit) throw new InvalidOperationException("fake init");
        Provider = waveProvider;
        PlaybackState = PlaybackState.Stopped;
    }
    public void Play()
    {
        PlayCount++;
        if (ThrowOnPlay) throw new InvalidOperationException("fake play");
        PlaybackState = PlaybackState.Playing;
    }
    internal void FinishPlayback()
    {
        PlaybackState = PlaybackState.Stopped;
        PlaybackStopped?.Invoke(this, new StoppedEventArgs());
    }
    public void Pause() => PlaybackState = PlaybackState.Paused;
    public void Stop()
    {
        StopCount++;
        if (ThrowOnStop) throw new InvalidOperationException("fake stop");
        PlaybackState = PlaybackState.Stopped;
    }
    public void Dispose()
    {
        DisposeCount++;
        if (ThrowOnDispose) throw new InvalidOperationException("fake dispose");
        PlaybackState = PlaybackState.Stopped;
    }

    /// <summary>手动充当设备回调线程：向真实 mixer 要 float 样本并保存，绝不触碰游戏对象。</summary>
    internal float[] Pump(int frames, int chunkFrames = 2048)
    {
        if (Provider == null) return Array.Empty<float>();
        var result = new List<float>(frames * 2);
        var bytes = new byte[chunkFrames * 8];
        int left = frames;
        while (left > 0)
        {
            int ask = Math.Min(left, chunkFrames);
            ReadCalls++;
            int got = Provider.Read(bytes, 0, ask * 8);
            int gotFrames = got / 8;
            if (gotFrames <= 0)
            {
                if (PlaybackState == PlaybackState.Playing) FinishPlayback();
                break;
            }
            for (int i = 0; i < gotFrames * 2; i++) result.Add(BitConverter.ToSingle(bytes, i * 4));
            left -= gotFrames;
        }
        return result.ToArray();
    }
}

internal static class AudioProbe
{
    internal static double Rms(float[] pcm, int channel)
    {
        double sum = 0;
        int n = 0;
        for (int i = channel; i < pcm.Length; i += 2) { sum += (double)pcm[i] * pcm[i]; n++; }
        return n == 0 ? 0 : Math.Sqrt(sum / n);
    }
    internal static float Peak(float[] pcm)
    {
        float p = 0;
        for (int i = 0; i < pcm.Length; i++) if (Math.Abs(pcm[i]) > p) p = Math.Abs(pcm[i]);
        return p;
    }
    internal static int NonZero(float[] pcm, float eps = 1e-7f)
    {
        int n = 0;
        for (int i = 0; i < pcm.Length; i++) if (Math.Abs(pcm[i]) > eps) n++;
        return n;
    }
    internal static float[] DecodeStereo(string path)
    {
        using var reader = new WaveFileReader(path);
        var source = reader.ToSampleProvider();
        var list = new List<float>();
        var block = new float[4096 * source.WaveFormat.Channels];
        int n;
        while ((n = source.Read(block, 0, block.Length)) > 0)
            for (int i = 0; i < n; i++) list.Add(block[i]);
        return list.ToArray();
    }
    internal static float[] DecodeMono(string path)
    {
        using var reader = new WaveFileReader(path);
        var source = reader.ToSampleProvider();
        var list = new List<float>();
        var block = new float[4096];
        int n;
        while ((n = source.Read(block, 0, block.Length)) > 0)
            for (int i = 0; i < n; i++) list.Add(block[i]);
        return list.ToArray();
    }

    /// <summary>独立重算 HRIR 卷积参考，用来核对实际 mixer 写出的左右耳样本；测试端不做去重/归属。</summary>
    internal static float[] ExpectedDirectional(float[] stereo, float[] left, float[] right, int frames, float gain)
    {
        int m = stereo.Length / 2;
        var mono = new float[m];
        for (int i = 0; i < m; i++) mono[i] = (stereo[i * 2] + stereo[i * 2 + 1]) * 0.5f;
        var ans = new float[frames * 2];
        for (int pos = 0; pos < frames; pos++)
        {
            int low = Math.Max(0, pos - (m - 1));
            int high = Math.Min(pos, Math.Max(left.Length, right.Length) - 1);
            double l = 0, r = 0;
            for (int k = low; k <= high; k++)
            {
                float sample = mono[pos - k];
                if (k < left.Length) l += sample * left[k];
                if (k < right.Length) r += sample * right[k];
            }
            ans[pos * 2] = (float)l * gain;
            ans[pos * 2 + 1] = (float)r * gain;
            float lim = 0.98f;
            if (ans[pos * 2] > lim) ans[pos * 2] = lim; else if (ans[pos * 2] < -lim) ans[pos * 2] = -lim;
            if (ans[pos * 2 + 1] > lim) ans[pos * 2 + 1] = lim; else if (ans[pos * 2 + 1] < -lim) ans[pos * 2 + 1] = -lim;
        }
        return ans;
    }
    internal static double MaxDifference(float[] a, float[] b, int compare)
    {
        int n = Math.Min(compare, Math.Min(a.Length, b.Length));
        double max = 0;
        for (int i = 0; i < n; i++)
        {
            double d = Math.Abs(a[i] - b[i]);
            if (d > max) max = d;
        }
        return max;
    }
    internal static bool EqualSamples(float[] a, float[] b, int compare, double tolerance = 1e-5)
        => MaxDifference(a, b, compare) <= tolerance;
}
