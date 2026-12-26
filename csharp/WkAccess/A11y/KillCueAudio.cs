using NAudio.Wave;

namespace WkAccess.A11y;

/// <summary>
/// 第 50 项专用的一条击杀提示音输出：独立 WaveOutEvent、独立混音器，只接收事先摘好的
/// 浮点样本和方位。不调用、不停止 SpatialBeep 的扫描/预警/导航/路标设备，也不接触游戏对象。
/// 同一次群杀的多个声部同时混入；生命周期由 KillCueRuntime 显式 Start/Stop，无定时器或轮询。
/// </summary>
internal static class KillCueAudio
{
    internal const int SampleRate = 44100;
    internal const float DirectionalGain = 1.25f;
    const int AzimuthCount = 72;
    static readonly object Gate = new object();

    static Func<IWavePlayer>? _factory;
    static IWavePlayer? _output;
    static KillCueMixer? _mixer;
    static float[]? _monoSample;
    static float[]? _stereoSample;
    static float[][][]? _hrirs;
    static bool _playing;
    static int _volume = 100;
    static bool _loadFailureLogged;
    static bool _deviceFailureLogged;
    static string _baseDir = "";

    /// <summary>每个方向声道的主声部是否由本类持有。仅用于离线检查和关闭开关时切声。</summary>
    internal static bool IsPlaying => _playing;
    internal static bool HasDirectionalBank => _hrirs != null;
    internal static int ActiveVoiceCount { get { lock (Gate) return _mixer?.Count ?? 0; } }
    internal static int ActivePreviewVoiceCount { get { lock (Gate) return _mixer?.PreviewCount ?? 0; } }
    internal static int Volume { get { lock (Gate) return _volume; } }
    internal static void ResetVolumeForConfigLoad() { lock (Gate) _volume = 100; }
    internal static void SetVolume(int percent) { lock (Gate) _volume = Math.Max(0, Math.Min(100, percent)); }

    /// <summary>
    /// 重载/重复初始化安全：先释放上一份设备、样本与未播完的声部，再读固定的 death.wav 和 HRTF。
    /// factory 只给离线检查注入会记录数据的输出设备；正式调用不传。
    /// </summary>
    internal static void Start(string modDir, Func<IWavePlayer>? factory = null)
    {
        lock (Gate)
        {
            StopLocked();
            _factory = factory ?? (() => new WaveOutEvent { DesiredLatency = 120, NumberOfBuffers = 3 });
            _baseDir = modDir ?? "";
            _loadFailureLogged = false;
            _deviceFailureLogged = false;
            string samplePath = Path.Combine(_baseDir, "sounds", "death.wav");
            try
            {
                _stereoSample = ReadClip(samplePath, out float[] mono);
                _monoSample = mono;
            }
            catch (Exception ex)
            {
                _stereoSample = null;
                _monoSample = null;
                LogLoadFailure("sounds/death.wav", ex);
            }
            try { _hrirs = ReadHrirBank(Path.Combine(_baseDir, "hrtf")); }
            catch (Exception ex)
            {
                _hrirs = null;
                LogLoadFailure("hrtf", ex);
            }
        }
    }

    /// <summary>
    /// 提交一次已确认归属的击杀。azimuth=null 或方向数据不可用时播放原始立体声；
    /// 有可信方位且 HRIR 齐全时从该方向渲染。文件缺失/设备异常只返回 false，不抛出。
    /// </summary>
    internal static bool Submit(double? azimuth)
    {
        lock (Gate) return SubmitLocked(azimuth, preview: false);
    }

    /// <summary>
    /// 第 41 项：在同一个独立混音器里加入一条只供菜单试听的原声音效声部。
    /// 与实战击杀共用已解码样本、音量与设备，不改变 KillCueSettings.Enabled；
    /// 只标成试听，退出菜单时可单独摘掉，绝不清理或停掉实战声部。
    /// </summary>
    internal static bool PlayPreview()
    {
        lock (Gate)
        {
            _mixer?.ClearPreviews();
            return SubmitLocked(azimuth: null, preview: true);
        }
    }

    /// <summary>退出/切换只摘掉标成试听的声部；实战声部原样留在同一个混音器。</summary>
    internal static void ClearPreviewVoices()
    {
        lock (Gate) _mixer?.ClearPreviews();
    }

    static bool SubmitLocked(double? azimuth, bool preview)
    {
        if (_monoSample == null || _stereoSample == null) return false;
        if (_volume <= 0) return false;                    // 音量 0 不启动设备也不占声部
        float gain = _volume / 100f;
        try
        {
            if (_output == null && !EnsureOutputLocked()) return false;
            var mixer = _mixer;
            if (mixer == null) return false;
            KillCueVoice? voice = null;
            if (azimuth.HasValue && IsFinite(azimuth.Value) && _hrirs != null && _monoSample.Length > 0)
            {
                int index = AzimuthIndex(azimuth.Value);
                try
                {
                    voice = new KillCueDirectionalVoice(
                        _monoSample, _hrirs[index][0], _hrirs[index][1], DirectionalGain * gain);
                }
                catch (Exception ex)
                {
                    voice = null;
                    ReportDeviceFailure("direction", ex);
                }
            }
            voice ??= new KillCueClipVoice(_stereoSample, gain, preview);
            mixer.Add(voice);
            if (_playing) return true;
            try
            {
                _output!.Play();
                _playing = true;
                return true;
            }
            catch (Exception ex)
            {
                mixer.Clear();
                DisposeOutputLocked();
                ReportDeviceFailure("play", ex);
                return false;
            }
        }
        catch (Exception ex)
        {
            ReportDeviceFailure("submit", ex);
            return false;
        }
    }

    /// <summary>关闭击杀提示音时只静掉本路正在响的声部，设备留给下一次开启，不碰任何别的声道。</summary>
    internal static void ClearVoices()
    {
        lock (Gate) _mixer?.Clear();
    }

    /// <summary>卸载/热重载：停掉并释放专用设备，丢掉样本、HRTF 和未播完声部；可重复调用。</summary>
    internal static void Stop()
    {
        lock (Gate) StopLocked();
    }

    static bool EnsureOutputLocked()
    {
        try
        {
            var mixer = new KillCueMixer();
            var pcm = new KillCuePcmProvider(mixer);
            var output = _factory!.Invoke();
            if (output == null) { ReportDeviceFailure("factory", null); return false; }
            try { output.Init(pcm); }
            catch
            {
                try { output.Dispose(); } catch { }
                throw;
            }
            output.PlaybackStopped += OnPlaybackStopped;
            _mixer = mixer;
            _output = output;
            _playing = false;
            return true;
        }
        catch (Exception ex)
        {
            ReportDeviceFailure("init", ex);
            return false;
        }
    }

    // 空混音器返回 EOF，设备自行结束本次播放。结束通知到达前若又有击杀，
    // Submit 已放入声部，此处续播一次，避免在最后一次 Read 与通知之间漏掉。
    static void OnPlaybackStopped(object? sender, StoppedEventArgs args)
    {
        lock (Gate)
        {
            var output = _output;
            if (output == null || !ReferenceEquals(output, sender)) return;
            _playing = false;
            if (args.Exception != null)
            {
                ReportDeviceFailure("stopped", args.Exception);
                DisposeOutputLocked();
                return;
            }
            if (_mixer == null || _mixer.Count == 0) return;
            try { output.Play(); _playing = true; }
            catch (Exception ex)
            {
                ReportDeviceFailure("resume", ex);
                DisposeOutputLocked();
            }
        }
    }

    static void StopLocked()
    {
        if (_output != null || _playing)
        {
            if (_output != null) _output.PlaybackStopped -= OnPlaybackStopped;
            try { _output?.Stop(); } catch { }
        }
        DisposeOutputLocked();
        _mixer = null;
        _monoSample = null;
        _stereoSample = null;
        _hrirs = null;
        _factory = null;
        _baseDir = "";
    }

    static void DisposeOutputLocked()
    {
        var output = _output;
        _output = null;
        _playing = false;
        _mixer?.Clear();
        if (output != null)
        {
            output.PlaybackStopped -= OnPlaybackStopped;
            try { output.Dispose(); } catch { }
        }
    }

    static void LogLoadFailure(string part, Exception ex)
    {
        if (_loadFailureLogged) return;
        _loadFailureLogged = true;
        A11yLog.Warning($"[KillCue] 提示音资源不可用 {part}: {ex.GetType().Name}");
    }

    static void ReportDeviceFailure(string stage, Exception? ex)
    {
        if (_deviceFailureLogged) return;
        _deviceFailureLogged = true;
        A11yLog.Warning($"[KillCue] 播放不可用 stage={stage}: {ex?.GetType().Name ?? "null"}");
    }

    static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal static int AzimuthIndex(double degrees)
    {
        double normalized = degrees % 360.0;
        if (normalized < 0) normalized += 360.0;
        int index = ((int)Math.Round(normalized / 5.0) % AzimuthCount + AzimuthCount) % AzimuthCount;
        return index;
    }

    /// <summary>读 PCM 样本，保留原立体声供无方向时使用，同时取左右均值作 HRIR 的干声输入。</summary>
    static float[] ReadClip(string path, out float[] mono)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("missing", path);
        using var reader = new WaveFileReader(path);
        if (reader.WaveFormat.SampleRate != SampleRate)
            throw new InvalidDataException("sample rate is not 44100");
        var source = reader.ToSampleProvider();
        int channels = source.WaveFormat.Channels;
        if (channels != 1 && channels != 2) throw new InvalidDataException("channels must be 1 or 2");
        var all = ReadFloat(source, 0);
        int frames = all.Length / channels;
        if (frames == 0) throw new InvalidDataException("empty clip");
        var stereo = new float[frames * 2];
        mono = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            float l = all[i * channels];
            float r = channels == 2 ? all[i * channels + 1] : l;
            stereo[i * 2] = l;
            stereo[i * 2 + 1] = r;
            mono[i] = (l + r) * 0.5f;
        }
        return stereo;
    }

    static float[][][] ReadHrirBank(string dir)
    {
        var result = new float[AzimuthCount][][];
        for (int i = 0; i < AzimuthCount; i++)
        {
            int az = i * 5;
            string num = az.ToString("D3");
            float[] left = ReadMono(Path.Combine(dir, $"L0e{num}a.wav"));
            float[] right = ReadMono(Path.Combine(dir, $"R0e{num}a.wav"));
            if (left.Length == 0 || right.Length == 0) throw new InvalidDataException("empty HRIR");
            result[i] = new[] { left, right };
        }
        return result;
    }

    static float[] ReadMono(string path)
    {
        using var reader = new WaveFileReader(path);
        if (reader.WaveFormat.SampleRate != SampleRate || reader.WaveFormat.Channels != 1)
            throw new InvalidDataException("unexpected HRIR format");
        return ReadFloat(reader.ToSampleProvider(), 0);
    }

    static float[] ReadFloat(ISampleProvider source, int limit)
    {
        var data = new List<float>();
        var block = new float[4096 * Math.Max(1, source.WaveFormat.Channels)];
        int n;
        while ((n = source.Read(block, 0, block.Length)) > 0)
        {
            for (int i = 0; i < n; i++) data.Add(block[i]);
            if (limit > 0 && data.Count >= limit) break;
        }
        if (limit > 0 && data.Count > limit) data.RemoveRange(limit, data.Count - limit);
        return data.ToArray();
    }
}

/// <summary>把 ISampleProvider 的 float 样本按小端 IEEE float 交给 IWaveProvider，供独立设备读取。
/// 不用 NAudio 的 WaveBuffer 联合体转换，避免旧版实现依赖重叠引用数组。</summary>
internal sealed class KillCuePcmProvider : IWaveProvider
{
    readonly ISampleProvider _source;
    readonly WaveFormat _format;
    float[] _scratch;
    internal KillCuePcmProvider(ISampleProvider source)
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

/// <summary>设备回调只碰预读好的浮点数组；声部在回调线程逐个串行渲染，增删在短锁内完成。</summary>
internal sealed class KillCueMixer : ISampleProvider
{
    const float Limit = 0.98f;
    readonly object _gate = new object();
    readonly List<KillCueVoice> _voices = new List<KillCueVoice>();
    static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(
        KillCueAudio.SampleRate, 2);

    public WaveFormat WaveFormat => Format;
    internal int Count { get { lock (_gate) return _voices.Count; } }
    internal int PreviewCount
    {
        get
        {
            lock (_gate)
            {
                int count = 0;
                for (int i = 0; i < _voices.Count; i++) if (_voices[i].IsPreview) count++;
                return count;
            }
        }
    }
    internal void Add(KillCueVoice voice)
    {
        if (voice == null) return;
        lock (_gate) _voices.Add(voice);
    }
    internal void Clear()
    {
        lock (_gate) _voices.Clear();
    }
    internal void ClearPreviews()
    {
        lock (_gate)
        {
            for (int i = _voices.Count - 1; i >= 0; i--)
                if (_voices[i].IsPreview) _voices.RemoveAt(i);
        }
    }
    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / 2;
        int samples = frames * 2;
        if (samples < 0 || offset < 0 || offset + samples > buffer.Length) return 0;
        Array.Clear(buffer, offset, samples);
        lock (_gate)
        {
            if (_voices.Count == 0) return 0;
            for (int i = _voices.Count - 1; i >= 0; i--)
            {
                var voice = _voices[i];
                voice.Render(buffer, offset, frames);
                if (voice.Done) _voices.RemoveAt(i);
            }
        }
        for (int i = offset; i < offset + samples; i++)
        {
            float v = buffer[i];
            if (float.IsNaN(v)) v = 0f;
            else if (v > Limit) v = Limit;
            else if (v < -Limit) v = -Limit;
            buffer[i] = v;
        }
        return samples;
    }
}

internal abstract class KillCueVoice
{
    internal abstract bool Done { get; }
    internal virtual bool IsPreview => false;
    internal abstract void Render(float[] buffer, int offset, int frames);
}

/// <summary>无方向时的普通提示音：原始左右声道原样等量输出，不冒充“正前方 HRTF”。</summary>
internal sealed class KillCueClipVoice : KillCueVoice
{
    readonly float[] _interleaved;
    readonly float _gain;
    readonly bool _preview;
    int _frame;
    internal KillCueClipVoice(float[] interleaved, float gain, bool preview = false)
    {
        _interleaved = interleaved;
        _gain = gain;
        _preview = preview;
    }
    internal override bool Done => _frame >= _interleaved.Length / 2;
    internal override bool IsPreview => _preview;
    internal override void Render(float[] buffer, int offset, int frames)
    {
        int total = _interleaved.Length / 2;
        int n = Math.Min(frames, total - _frame);
        for (int i = 0; i < n; i++)
        {
            int source = (_frame + i) * 2;
            int target = offset + i * 2;
            buffer[target] += _interleaved[source] * _gain;
            buffer[target + 1] += _interleaved[source + 1] * _gain;
        }
        _frame += n;
    }
}

/// <summary>方向提示音：单声道干声分别与目标方向的左右耳 HRIR 卷积，尾音完整播完。</summary>
internal sealed class KillCueDirectionalVoice : KillCueVoice
{
    readonly float[] _mono;
    readonly float[] _left;
    readonly float[] _right;
    readonly float _gain;
    readonly int _length;
    int _frame;
    internal KillCueDirectionalVoice(float[] mono, float[] left, float[] right, float gain)
    {
        _mono = mono;
        _left = left;
        _right = right;
        _gain = gain;
        _length = mono.Length + Math.Max(left.Length, right.Length) - 1;
    }
    internal override bool Done => _frame >= _length;
    internal override void Render(float[] buffer, int offset, int frames)
    {
        int n = Math.Min(frames, _length - _frame);
        int m = _mono.Length;
        for (int f = 0; f < n; f++)
        {
            int position = _frame + f;
            int low = Math.Max(0, position - (m - 1));
            int high = Math.Min(Math.Max(_left.Length, _right.Length) - 1, position);
            double l = 0, r = 0;
            for (int k = low; k <= high; k++)
            {
                float sample = _mono[position - k];
                if (k < _left.Length) l += sample * _left[k];
                if (k < _right.Length) r += sample * _right[k];
            }
            int target = offset + f * 2;
            buffer[target] += (float)l * _gain;
            buffer[target + 1] += (float)r * _gain;
        }
        _frame += n;
    }
}
