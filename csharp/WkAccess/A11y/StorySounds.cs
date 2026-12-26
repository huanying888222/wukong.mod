using NAudio.Wave;

namespace WkAccess.A11y;

internal enum StoryCue { Start, End }

/// <summary>
/// 第 36 项剧情开始/结束音的独立输出。两条真实音轨各有独立开关、音量与声道；
/// 试听走单独的第三声道，不占世界剧情声道。没有常驻线程、定时器或背景播放队列。
/// </summary>
internal static class StorySounds
{
    internal const int DefaultVolume = 100;
    private const int StartLane = 0;
    private const int EndLane = 1;
    private const int PreviewLane = 2;
    private static readonly object Gate = new();
    private static readonly bool[] Enabled = { true, true };
    private static readonly int[] Volumes = { DefaultVolume, DefaultVolume };
    private static readonly float[]?[] Clips = new float[2][];
    private static StoryCueMixer? _mixer;
    private static IWavePlayer? _output;
    private static int _preview = -1;

    /// <summary>仅供离线检查注入会记录初始化和播放调用的设备；正式路径为 null，使用 NAudio WaveOutEvent。</summary>
    internal static Func<IWavePlayer>? DeviceFactory = null;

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
                try { Clips[i] = ReadClip(Path.Combine(modDir, "sounds", file)); }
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
            if (!on) _mixer?.Clear(index == 0 ? StartLane : EndLane);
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
            _mixer?.Clear(index == 0 ? StartLane : EndLane);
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
            float[]? clip = Clips[index];
            if (clip == null) return;
            if (preview)
            {
                ClearPreviewLocked();
                _preview = index;
            }
            int lane = preview ? PreviewLane : (index == 0 ? StartLane : EndLane);
            if (!EnsureOutputLocked()) return;
            _mixer!.Set(lane, clip, Volumes[index] / 100f);
            try
            {
                if (_output!.PlaybackState != PlaybackState.Playing) _output.Play();
            }
            catch (Exception ex)
            {
                Warn("play", ex);
                StopLocked();
            }
        }
    }

    /// <summary>退订/换图/卸载时停掉所有剧情音与试听并释放设备；不改变玩家调好的开关与音量。</summary>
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
        _mixer?.Clear(PreviewLane);
    }

    private static bool EnsureOutputLocked()
    {
        if (_output != null && _mixer != null) return true;
        IWavePlayer? device = null;
        StoryCueMixer? mixer = null;
        try
        {
            mixer = new StoryCueMixer();
            device = DeviceFactory != null
                ? DeviceFactory()
                : new WaveOutEvent { DesiredLatency = 120, NumberOfBuffers = 3 };
            if (device == null) throw new InvalidOperationException("no audio device");
            device.Init(new StoryCuePcmProvider(mixer));
            _mixer = mixer;
            _output = device;
            return true;
        }
        catch (Exception ex)
        {
            try { device?.Dispose(); } catch { }
            Warn("device", ex);
            _mixer = null;
            _output = null;
            return false;
        }
    }

    private static void StopLocked()
    {
        var output = _output;
        var mixer = _mixer;
        _output = null;
        _mixer = null;
        _preview = -1;
        mixer?.ClearAll();
        if (output != null)
        {
            try { output.Stop(); } catch { }
            try { output.Dispose(); } catch { }
        }
    }

    private static void Warn(string stage, Exception ex) =>
        A11yLog.Warning($"[StoryAudio] {stage}: {ex.GetType().Name}");

    /// <summary>只接受 44.1kHz 单/双声道的非空 PCM，转成统一的双声道浮点；不改音高、不重采样。</summary>
    private static float[] ReadClip(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("missing story cue", path);
        using var reader = new WaveFileReader(path);
        var source = reader.ToSampleProvider();
        if (source.WaveFormat.SampleRate != StoryCueMixer.SampleRate)
            throw new InvalidDataException("story cue must be 44100 Hz");
        int channels = source.WaveFormat.Channels;
        if (channels != 1 && channels != 2) throw new InvalidDataException("story cue must be mono or stereo");
        var all = new List<float>();
        var block = new float[4096 * channels];
        int got;
        while ((got = source.Read(block, 0, block.Length)) > 0)
            for (int i = 0; i < got; i++) all.Add(block[i]);
        int frames = all.Count / channels;
        if (frames == 0) throw new InvalidDataException("empty story cue");
        var stereo = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            float left = all[i * channels];
            stereo[i * 2] = left;
            stereo[i * 2 + 1] = channels == 2 ? all[i * channels + 1] : left;
        }
        return stereo;
    }
}

internal sealed class StoryCuePcmProvider : IWaveProvider
{
    private readonly ISampleProvider _source;
    private readonly WaveFormat _format;
    private float[] _scratch;

    internal StoryCuePcmProvider(ISampleProvider source)
    {
        _source = source;
        _format = source.WaveFormat;
        _scratch = new float[4096 * _format.Channels];
    }

    public WaveFormat WaveFormat => _format;

    public int Read(byte[] buffer, int offset, int count)
    {
        int samples = count / 4;
        if (samples <= 0) return 0;
        if (_scratch.Length < samples) _scratch = new float[samples];
        int got = _source.Read(_scratch, 0, samples);
        if (got <= 0) return 0;
        Buffer.BlockCopy(_scratch, 0, buffer, offset, got * 4);
        return got * 4;
    }
}

internal sealed class StoryCueMixer : ISampleProvider
{
    internal const int SampleRate = 44100;
    private const int LaneCount = 3;
    private readonly object _gate = new();
    private readonly Voice?[] _lanes = new Voice?[LaneCount];
    private static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);

    public WaveFormat WaveFormat => Format;

    internal void Set(int lane, float[] data, float gain)
    {
        lock (_gate) _lanes[lane] = new Voice { Data = data, Gain = gain };
    }

    internal void Clear(int lane)
    {
        lock (_gate) _lanes[lane] = null;
    }

    internal void ClearAll()
    {
        lock (_gate) Array.Clear(_lanes, 0, _lanes.Length);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int total = count & ~1;
        if (total <= 0 || total > buffer.Length - offset) return 0;
        lock (_gate)
        {
            bool active = false;
            for (int lane = 0; lane < _lanes.Length; lane++)
            {
                var voice = _lanes[lane];
                if (voice != null && voice.Position < voice.Data.Length / 2) { active = true; break; }
            }
            if (!active) return 0;
            Array.Clear(buffer, offset, total);
            int frames = total / 2;
            for (int lane = 0; lane < _lanes.Length; lane++)
            {
                var voice = _lanes[lane];
                if (voice == null) continue;
                int sourceFrames = voice.Data.Length / 2;
                int n = Math.Min(frames, sourceFrames - voice.Position);
                for (int i = 0; i < n; i++)
                {
                    int source = (voice.Position + i) * 2;
                    int target = offset + i * 2;
                    buffer[target] += voice.Data[source] * voice.Gain;
                    buffer[target + 1] += voice.Data[source + 1] * voice.Gain;
                }
                voice.Position += n;
                if (voice.Position >= sourceFrames) _lanes[lane] = null;
            }
            for (int i = offset; i < offset + total; i++)
            {
                float value = buffer[i];
                if (float.IsNaN(value)) value = 0f;
                else if (value > 0.98f) value = 0.98f;
                else if (value < -0.98f) value = -0.98f;
                buffer[i] = value;
            }
        }
        return total;
    }

    private sealed class Voice
    {
        internal float[] Data = Array.Empty<float>();
        internal float Gain;
        internal int Position;
    }
}
