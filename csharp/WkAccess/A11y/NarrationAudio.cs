using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WkAccess.A11y;

/// <summary>
/// 第39项：只给本地口述 WAV 使用的一条独立输出。
/// 不引用战斗预警/导航等任何现有 WaveOutEvent；设备只在真正播放口述时懒创建，卸载时释放。
/// 音频回调只读已经解码完的不可变浮点样本，不访问游戏对象，也不做文件 I/O。
/// </summary>
internal static class NarrationAudio
{
    private static readonly object Gate = new();
    private static readonly VoiceMixer Mixer = new();
    private static IWavePlayer? _device;
    private static long _retryAfter;

    // 专项可替换设备；生产保持 null，走真实 WaveOutEvent。
    internal static Func<IWavePlayer>? DeviceFactory { get; set; }

    internal static bool IsPlaying
    {
        get { lock (Gate) return Mixer.HasSource; }
    }

    /// <summary>提交一段已解码且已做响度处理的本地录音；同一时间只有这一条口述。</summary>
    internal static bool Submit(Clip clip)
    {
        lock (Gate)
        {
            long now = NarrationClock.Now;
            if (_retryAfter != 0 && now < _retryAfter) return false;
            try
            {
                if (_device != null && _device.PlaybackState != PlaybackState.Playing)
                {
                    // 设备丢状态时先释放旧实例与旧声部，禁止旧句借新设备继续。
                    CloseLocked();
                }
                if (_device == null)
                {
                    IWavePlayer device = DeviceFactory != null
                        ? DeviceFactory()
                        : new WaveOutEvent { DesiredLatency = 120, NumberOfBuffers = 3 };
                    _device = device;
                    device.Init(Mixer);
                    device.Play();
                }
                Mixer.Set(clip.Player(1f));
                return true;
            }
            catch (Exception ex)
            {
                CloseLocked();
                _retryAfter = now + 2000;
                NarrationLog.WarningLimited("narration:output", ex);
                return false;
            }
        }
    }

    /// <summary>只清掉当前声部；设备保留到下个声部或卸载。重复调用安全。</summary>
    internal static void Clear() => Mixer.Set(null);

    /// <summary>卸载：清声部并停止、释放本功能自己的设备，不触碰其他音频实例。</summary>
    internal static void Stop()
    {
        IWavePlayer? old;
        lock (Gate)
        {
            Mixer.Set(null);
            old = _device;
            _device = null;
            _retryAfter = 0;
        }
        if (old == null) return;
        try { old.Stop(); }
        catch (Exception ex) { NarrationLog.WarningLimited("narration:stop", ex); }
        try { old.Dispose(); }
        catch (Exception ex) { NarrationLog.WarningLimited("narration:dispose", ex); }
    }

    private static void CloseLocked()
    {
        Mixer.Set(null);
        var old = _device;
        _device = null;
        if (old == null) return;
        try { old.Stop(); }
        catch (Exception ex) { NarrationLog.WarningLimited("narration:stop", ex); }
        try { old.Dispose(); }
        catch (Exception ex) { NarrationLog.WarningLimited("narration:dispose", ex); }
    }

    /// <summary>唯一的声部槽。音频线程只读浮点样本，槽的更换由短锁互斥。</summary>
    private sealed class VoiceMixer : ISampleProvider
    {
        private readonly object _sync = new();
        private ISampleProvider? _source;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SpatialBeep.SR, 2);
        internal bool HasSource
        {
            get { lock (_sync) return _source != null; }
        }

        internal void Set(ISampleProvider? source)
        {
            lock (_sync) _source = source;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            lock (_sync)
            {
                int read = 0;
                try
                {
                    if (_source != null)
                    {
                        read = _source.Read(buffer, offset, count);
                        if (read <= 0)
                        {
                            read = 0;
                            _source = null;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _source = null;
                    read = 0;
                    NarrationLog.WarningLimited("narration:read", ex);
                }
                if (read < count) Array.Clear(buffer, offset + read, count - read);
                // 静音不等于流结束；WaveOutEvent 才能继续服务下一句口述。
                return count;
            }
        }
    }

    /// <summary>已完整解码、统一为 44.1 kHz 立体声浮点样本的录音。</summary>
    internal sealed class Clip
    {
        private readonly float[] samples;
        private readonly WaveFormat format;

        private Clip(WaveFormat format, float[] samples)
        {
            this.format = format;
            this.samples = samples;
        }

        internal float Peak => samples.Length == 0 ? 0 : samples.Max(v => Math.Abs(v));

        internal static Clip Load(string path)
        {
            using var wav = new WaveFileReader(path);
            var source = wav.ToSampleProvider();
            return new Clip(source.WaveFormat, ReadAll(source));
        }

        private static float[] ReadAll(ISampleProvider source)
        {
            var data = new List<float>();
            var block = new float[4096 * source.WaveFormat.Channels];
            int n;
            while ((n = source.Read(block, 0, block.Length)) > 0)
                for (int i = 0; i < n; i++) data.Add(block[i]);
            if (data.Count == 0) throw new InvalidDataException("Empty narration sample");
            return data.ToArray();
        }

        internal float[] Samples => samples;
        internal WaveFormat Format => format;

        internal Cursor Player(float volume) => new Cursor(this, volume);

        /// <summary>把任意合法 PCM 样本统一到与其他音频一致的 44.1 kHz 立体声浮点。</summary>
        internal Clip ForMix()
        {
            if (format.Channels == 2 && format.SampleRate == SpatialBeep.SR) return this;
            ISampleProvider source = Player(1);
            if (format.SampleRate != SpatialBeep.SR)
                source = new WdlResamplingSampleProvider(source, SpatialBeep.SR);
            if (format.Channels == 1) source = new MonoToStereoSampleProvider(source);
            if (source.WaveFormat.Channels != 2) throw new InvalidDataException("Unsupported narration channel count");
            return new Clip(source.WaveFormat, ReadAll(source));
        }

        /// <summary>
        /// 载入时完成协作版的旁白响度处理：以约 2 ms 为块，平滑提升到约 +3 dB RMS，
        /// 峰值不超过 0.92，最大提升 1.75 倍。不改变 WAV 原文、时长或声部调度。
        /// 只在加载时执行；不得在音频回调或游戏帧里做这些计算。
        /// </summary>
        internal static Clip LoadNarration(string path)
        {
            var clip = Load(path).ForMix();
            const float target = 1.41253754f;
            const float ceiling = .92f;
            int block = (clip.format.SampleRate / 500) * clip.format.Channels;
            var data = clip.samples;
            var gains = new float[(data.Length + block - 1) / block];
            var caps = new float[gains.Length];
            var energy = new double[gains.Length];
            var linear = new double[gains.Length];
            var quadratic = new double[gains.Length];
            double desired = 0;
            for (int i = 0; i < gains.Length; i++)
            {
                float peak = 0;
                int start = i * block, end = Math.Min(data.Length, start + block);
                for (int j = start; j < end; j += 2)
                {
                    float l = data[j], r = data[j + 1];
                    peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
                    double t = (double)(j - start) / (end - start);
                    double power = l * l + r * r;
                    energy[i] += power;
                    linear[i] += power * t;
                    quadratic[i] += power * t * t;
                }
                caps[i] = peak > 0 ? ceiling / peak : float.MaxValue;
                desired += energy[i] * target * target;
            }
            float drive = target;
            for (int pass = 0; pass < 10; pass++)
            {
                for (int i = 0; i < gains.Length; i++)
                {
                    gains[i] = Math.Min(drive, caps[i]);
                    if (i > 0) gains[i] = Math.Min(gains[i], gains[i - 1] + .12f);
                }
                double actual = 0;
                for (int i = 0; i < gains.Length; i++)
                {
                    float a = i == 0 ? gains[i] : Math.Min(gains[i - 1], gains[i]);
                    float b = i + 1 == gains.Length ? gains[i] : Math.Min(gains[i], gains[i + 1]);
                    double delta = b - a;
                    actual += a * a * energy[i] + 2 * a * delta * linear[i] + delta * delta * quadratic[i];
                }
                if (actual <= 0 || actual >= desired * .999 || drive >= 1.75f) break;
                drive = Math.Min(1.75f, drive * (float)Math.Sqrt(desired / actual));
            }
            float from = gains[0];
            for (int i = 0; i < gains.Length; i++)
            {
                float to = i + 1 < gains.Length ? Math.Min(gains[i], gains[i + 1]) : gains[i];
                int start = i * block, end = Math.Min(data.Length, start + block);
                float slope = (to - from) / (end - start);
                for (int j = start; j < end; j += 2)
                {
                    float gain = from + slope * (j - start);
                    data[j] *= gain;
                    data[j + 1] *= gain;
                }
                from = to;
            }
            return clip;
        }

        internal sealed class Cursor : ISampleProvider
        {
            private readonly Clip clip;
            private readonly object sync = new();
            private float gain;
            private int position;

            internal Cursor(Clip clip, float gain)
            {
                this.clip = clip;
                this.gain = gain;
            }

            public WaveFormat WaveFormat => clip.format;

            public int Read(float[] buffer, int offset, int count)
            {
                lock (sync)
                {
                    int n = Math.Min(count, clip.samples.Length - position);
                    for (int i = 0; i < n; i++) buffer[offset + i] = clip.samples[position + i] * gain;
                    position += n;
                    return n;
                }
            }
        }
    }
}
