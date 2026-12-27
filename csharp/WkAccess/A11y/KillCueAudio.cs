using NAudio.Wave;

namespace WkAccess.A11y;

/// <summary>击杀提示只提交到共享输出的 Kill 或 Preview 轨，群杀时保留每个目标的方向。</summary>
internal static class KillCueAudio
{
    internal const int SampleRate = 44100;
    internal const float DirectionalGain = 1.25f;
    const int AzimuthCount = 72;
    static readonly object Gate = new object();

    static float[]? _monoSample;
    static float[]? _stereoSample;
    static float[][][]? _hrirs;
    static int _volume = 100;
    static bool _loadFailureLogged;
    static bool _deviceFailureLogged;
    static string _baseDir = "";

    static KillCueMixer? Current(AudioLane lane) => ResidentAudio.Output?.Bus.Source(lane) as KillCueMixer;
    internal static bool HasDirectionalBank => _hrirs != null;
    internal static int ActiveVoiceCount => (Current(AudioLane.Kill)?.Count ?? 0) + ActivePreviewVoiceCount;
    internal static int ActivePreviewVoiceCount => Current(AudioLane.Preview)?.Count ?? 0;
    internal static int Volume { get { lock (Gate) return _volume; } }
    internal static void ResetVolumeForConfigLoad() { lock (Gate) _volume = 100; }
    internal static void SetVolume(int percent) { lock (Gate) _volume = Math.Max(0, Math.Min(100, percent)); }

    /// <summary>只载入样本和方向数据。输出设备由 ResidentAudio 统一管理。</summary>
    internal static void Start(string modDir)
    {
        lock (Gate)
        {
            StopLocked();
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

    internal static bool PlayPreview()
    {
        lock (Gate)
        {
            ClearPreviewVoices();
            return SubmitLocked(azimuth: null, preview: true);
        }
    }

    internal static void ClearPreviewVoices()
    {
        lock (Gate) ResidentAudio.ClearIf(AudioLane.Preview, Current(AudioLane.Preview));
    }

    static bool SubmitLocked(double? azimuth, bool preview)
    {
        if (_monoSample == null || _stereoSample == null) return false;
        if (_volume <= 0) return false;                    // 音量 0 不启动设备也不占声部
        float gain = _volume / 100f;
        try
        {
            var sink = ResidentAudio.Output;
            if (sink == null || !sink.EnsurePlaying()) return false;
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
            voice ??= new KillCueClipVoice(_stereoSample, gain);
            // 先确认设备仍有效。断线重开后不能把旧的群杀声部带到新输出。
            if (!preview && sink.Bus.Source(AudioLane.Kill) is KillCueMixer current &&
                current.TryAdd(voice)) return true;
            return sink.Submit(preview ? AudioLane.Preview : AudioLane.Kill, new KillCueMixer(voice));
        }
        catch (Exception ex)
        {
            ReportDeviceFailure("submit", ex);
            return false;
        }
    }

    internal static void ClearVoices()
    {
        lock (Gate)
        {
            ResidentAudio.Clear(AudioLane.Kill);
            ClearPreviewVoices();
        }
    }

    internal static void Stop()
    {
        lock (Gate) StopLocked();
    }

    static void StopLocked()
    {
        ClearVoices();
        _monoSample = null;
        _stereoSample = null;
        _hrirs = null;
        _baseDir = "";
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

/// <summary>同一次群杀混到 Kill 轨，读完后由常驻混音器摘除。</summary>
internal sealed class KillCueMixer : ISampleProvider
{
    const float Limit = 0.98f;
    readonly object _gate = new object();
    readonly List<KillCueVoice> _voices = new List<KillCueVoice>();
    static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(
        KillCueAudio.SampleRate, 2);

    public WaveFormat WaveFormat => Format;
    internal int Count { get { lock (_gate) return _voices.Count; } }
    internal KillCueMixer(KillCueVoice first) => _voices.Add(first);
    internal bool TryAdd(KillCueVoice voice)
    {
        lock (_gate)
        {
            // 已读空的旧混音器可能正在被音频线程摘除，新一声需换新实例。
            if (_voices.Count == 0) return false;
            _voices.Add(voice);
            return true;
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
    internal abstract void Render(float[] buffer, int offset, int frames);
}

/// <summary>无方向时的普通提示音：原始左右声道原样等量输出，不冒充“正前方 HRTF”。</summary>
internal sealed class KillCueClipVoice : KillCueVoice
{
    readonly float[] _interleaved;
    readonly float _gain;
    int _frame;
    internal KillCueClipVoice(float[] interleaved, float gain)
    {
        _interleaved = interleaved;
        _gain = gain;
    }
    internal override bool Done => _frame >= _interleaved.Length / 2;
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
